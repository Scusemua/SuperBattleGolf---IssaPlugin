using System.Collections;
using IssaPlugin.Network;
using IssaPlugin.Overlays;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    /// <summary>
    /// Attached to every player object via NetworkBridgePatches.
    ///
    /// The gunship is spawned on the server inside CmdStartAC130 so the
    /// server always holds a valid reference for mayday / cleanup.
    /// Its NetworkIdentity is passed to the owning client via TargetBeginAC130
    /// so the client can attach camera components to the same object.
    ///
    /// Global one-at-a-time lock: only one AC130 session may be active
    /// across all players at once (any phase: fly-in, on-station, fly-out,
    /// mayday). Lock lives in static server-side fields.
    /// </summary>
    public class AC130NetworkBridge : NetworkBridgeBase
    {
        // ================================================================
        //  Global server lock  (server only, static)
        // ================================================================

        /// Server-side reference to the active gunship GameObject.
        public static GameObject ActiveGunship =>
            GlobalSessionLock<AC130NetworkBridge>.Holder?._serverGunship;

        // ================================================================
        //  Per-instance server state
        // ================================================================

        private Coroutine _serverTimeout;
        private bool _serverSessionActive;
        private AutonomousVehicleSession _autonomousSession;
        private GameObject _serverGunship;
        private AC130FlyBehaviour _serverFlyBehaviour;
        private AC130MaydayBehaviour _serverMaydayBehaviour;
        private float _serverLastFireTime;
        private float _serverLastHeavyFireTime;

        /// Distance ahead of the gunship at which rockets are spawned, far enough that a
        /// rocket does not self-collide with the gunship mesh on its first physics step.
        internal const float RocketMuzzleOffset = 15f;

        /// <summary>
        /// Set by CmdPrepareGunshipRocket when the owning client has the gunship
        /// locked on. Consumed by RocketHomingPatch when the next rocket spawns.
        /// </summary>
        public bool PendingGunshipHoming;

        // ================================================================
        //  Per-instance client state  (owning client only)
        // ================================================================

        public bool LocalSessionActive { get; private set; }
        public bool LocalMaydayActive { get; private set; }

        private bool _forceEnd;
        private bool _maydayTriggered;

        public Camera LocalGunshipCamera { get; private set; }

        // ================================================================
        //  Mirror lifecycle
        // ================================================================

        public override void OnStopServer()
        {
            if (_serverSessionActive)
            {
                IssaPluginPlugin.Log.LogInfo(
                    "[AC130] Player disconnected during session — forcing cleanup."
                );
                ForceServerCleanup();
            }

            if (_autonomousSession != null && _autonomousSession.IsActive)
                _autonomousSession.Abort();
        }

        // Rate-limiting state for per-frame sends
        private float _maydayInputSendTimer;
        private float _lastMaydayDive;
        private float _lastMaydayRoll;
        private float _flightInputSendTimer;
        private float _lastAltitudeOffset = float.MinValue;
        private bool _lastBoosting;

        private const float InputSendInterval = 0.05f; // 20 Hz cap

        private void Update()
        {
            // Forward mayday input to the server while the owning client is in mayday.
            // Rate-limited to 20 Hz and only sent when input actually changes, so
            // the common case of no keys held (0, 0) generates at most one packet
            // per interval rather than one per frame.
            if (!LocalMaydayActive || !isOwned)
                return;

            var keyboard = Keyboard.current;
            float diveInfluence = 0f;
            float rollInfluence = 0f;

            if (keyboard != null)
            {
                if (keyboard[Key.W].isPressed || keyboard[Key.UpArrow].isPressed)
                    diveInfluence = -1f;
                if (keyboard[Key.S].isPressed || keyboard[Key.DownArrow].isPressed)
                    diveInfluence = 1f;
                if (keyboard[Key.A].isPressed || keyboard[Key.LeftArrow].isPressed)
                    rollInfluence = 1f;
                if (keyboard[Key.D].isPressed || keyboard[Key.RightArrow].isPressed)
                    rollInfluence = -1f;
            }

            bool changed = diveInfluence != _lastMaydayDive || rollInfluence != _lastMaydayRoll;
            _maydayInputSendTimer -= Time.deltaTime;

            if (changed || _maydayInputSendTimer <= 0f)
            {
                NetworkClient.Send(
                    new AC130MaydayInputMessage
                    {
                        DiveInfluence = diveInfluence,
                        RollInfluence = rollInfluence,
                    }
                );
                _lastMaydayDive = diveInfluence;
                _lastMaydayRoll = rollInfluence;
                _maydayInputSendTimer = InputSendInterval;
            }
        }

        // ================================================================
        //  Client → Server
        // ================================================================

        public void ServerStartAC130(bool autonomous)
        {
            if (_serverSessionActive || (_autonomousSession != null && _autonomousSession.IsActive))
            {
                IssaPluginPlugin.Log.LogWarning("[AC130] Session already active for this player.");
                connectionToClient.Send(new AC130BusyMessage());
                return;
            }

            if (GlobalSessionLock<AC130NetworkBridge>.IsActive)
            {
                IssaPluginPlugin.Log.LogWarning(
                    "[AC130] Another player's AC130 is already active."
                );
                connectionToClient.Send(new AC130BusyMessage());
                return;
            }

            var inventory = GetComponent<PlayerInventory>();
            if (inventory == null)
                return;

            var equipped = inventory.GetEffectivelyEquippedItem(true);
            if (equipped != ItemRegistry.AC130ItemType)
            {
                IssaPluginPlugin.Log.LogWarning("[AC130] Player does not have AC130 equipped.");
                return;
            }

            if (autonomous)
            {
                if (!GlobalSessionLock<AC130NetworkBridge>.TryAcquire(this))
                {
                    connectionToClient.Send(new AC130BusyMessage());
                    return;
                }

                _autonomousSession ??= new AutonomousVehicleSession(
                    this,
                    new AC130AutonomousLogic(this)
                );
                _autonomousSession.Begin(inventory);
                return;
            }

            ItemHelper.ConsumeEquippedItem(inventory);

            // ----------------------------------------------------------------
            //  Spawn the gunship on the server so we hold a valid reference
            //  for mayday detection, external destruction, and disconnect cleanup.
            // ----------------------------------------------------------------
            Vector3 orbitCenter = ComputeRaisedOrbitCenter(inventory.PlayerInfo.transform.position);

            GameObject gunshipGo = SpawnGunship(orbitCenter);

            if (gunshipGo == null)
            {
                IssaPluginPlugin.Log.LogError("[AC130] Failed to spawn gunship — aborting.");
                return;
            }

            _serverGunship = gunshipGo;
            _serverSessionActive = true;
            _ = GlobalSessionLock<AC130NetworkBridge>.TryAcquire(this);

            // Wire up external-destruction callback on the fly behaviour.
            _serverFlyBehaviour = gunshipGo.GetComponent<AC130FlyBehaviour>();
            if (_serverFlyBehaviour != null)
            {
                _serverFlyBehaviour.OnExternallyDestroyed = () =>
                {
                    if (_serverSessionActive)
                    {
                        IssaPluginPlugin.Log.LogInfo(
                            "[AC130] Gunship destroyed externally — triggering mayday."
                        );
                        ServerBeginMayday();
                    }
                };
            }

            // Wire up rocket-hit callbacks.
            var hitReceiver = gunshipGo.GetComponent<AC130HitReceiver>();
            if (hitReceiver != null)
            {
                var gunshipIdentityForDmg = gunshipGo.GetComponent<NetworkIdentity>();
                hitReceiver.OnHit += () =>
                {
                    if (
                        hitReceiver.HitsRequired > 0
                        && hitReceiver.HitCount > 0
                        && hitReceiver.HitCount < hitReceiver.HitsRequired
                    )
                    {
                        IssaPluginPlugin.Log.LogInfo(
                            $"[AC130] Damaged ({hitReceiver.HitCount}/{hitReceiver.HitsRequired}) — broadcasting smoke."
                        );
                        NetworkServer.SendToAll(
                            new AC130DamagedMessage { GunshipNetId = gunshipIdentityForDmg.netId }
                        );
                    }
                };

                hitReceiver.OnHitsExceeded = () =>
                {
                    ServerBeginMayday();
                };
            }

            var gunshipIdentity = gunshipGo.GetComponent<NetworkIdentity>();

            ServerBroadcastShooterState(true, ModConfig.AC130.RocketSpeedMultiplier.Value);

            NetworkServer.SendToAll(new AC130SoundMessage());
            ItemWarningBroadcaster.Broadcast(
                inventory.PlayerInfo.PlayerId.PlayerName,
                ItemRegistry.AC130ItemType,
                "AC-130 Gunship",
                trackedNetId: gunshipIdentity.netId,
                senderNetId: netId
            );
            connectionToClient.Send(
                new AC130BeginClientMessage
                {
                    GunshipNetId = gunshipIdentity.netId,
                    OrbitCenter = orbitCenter,
                }
            );
            _serverTimeout = StartCoroutine(ServerTimeoutRoutine());

            IssaPluginPlugin.Log.LogInfo("[AC130] Server session started.");
        }

        public void ServerEndAC130()
        {
            EndServerSession();
        }

        public void ServerFireAC130(Vector3 aimDirection, bool isHeavy)
        {
            if (!_serverSessionActive || _serverGunship == null)
                return;

            // Server-side rate limit — the client enforces its own cooldown too,
            // but this prevents a lagging or malicious client from over-firing.
            float cooldown = isHeavy
                ? ModConfig.AC130.HeavyFireCooldown.Value
                : ModConfig.AC130.FireCooldown.Value;
            ref float lastFireTime = ref (
                isHeavy ? ref _serverLastHeavyFireTime : ref _serverLastFireTime
            );
            if (Time.time - lastFireTime < cooldown)
                return;
            lastFireTime = Time.time;

            var inventory = GetComponent<PlayerInventory>();
            if (inventory == null)
                return;

            float jitterDeg = ModConfig.AC130.RocketAngularJitter.Value;
            Quaternion jitter = Quaternion.Euler(
                Random.Range(-jitterDeg, jitterDeg),
                Random.Range(-jitterDeg, jitterDeg),
                0f
            );

            // Use the server's authoritative gunship position rather than the
            // client-provided one, which may be a stale approximation.
            Vector3 gunshipPos = _serverGunship.transform.position;

            // Nudge the shot toward whichever player it was aimed most closely at.
            // Applied before the jitter so the random spread is added on top of the
            // corrected direction rather than being partly corrected away.
            aimDirection = AC130AimAssist.Apply(
                gunshipPos,
                aimDirection,
                inventory.PlayerInfo,
                isHeavy
            );

            // Offset along the aim direction so the rocket spawns outside the
            // gunship mesh — otherwise it immediately self-collides and explodes.
            Quaternion fireRotation = Quaternion.LookRotation(aimDirection, Vector3.up);
            Vector3 spawnPos = gunshipPos + aimDirection * RocketMuzzleOffset;
            float explosionScale = isHeavy
                ? ModConfig.AC130.HeavyRocketExplosionScale.Value
                : ModConfig.AC130.ExplosionScale.Value;
            AC130Item.SpawnRocketInDirection(
                inventory,
                spawnPos,
                jitter * fireRotation,
                explosionScale
            );
        }

        public void ServerTriggerMayday()
        {
            if (!_serverSessionActive)
                return;

            IssaPluginPlugin.Log.LogInfo("[AC130] Manual mayday triggered by player.");
            ServerBeginMayday();
        }

        /// <summary>
        /// Called by GunshipLockOnDetectionPatch while the player has the gunship
        /// locked on. Flags the server so the next rocket that spawns homes toward it.
        /// </summary>
        public void ServerPrepareGunshipRocket()
        {
            // No ActiveGunship null-guard here — mirrors ServerPrepareBomberRocket which
            // also sets the flag unconditionally. RocketHomingPatch verifies the
            // AC130GunshipMarker exists in the scene before attaching homing, so if no
            // gunship is present the flag is set but safely ignored at fire time.
            // The old guard (if ActiveGunship == null) return) caused homing to silently
            // fail during fly-out because ReleaseGlobalLock() nulls _activeSessionBridge
            // before the gunship is destroyed.
            PendingGunshipHoming = true;
        }

        /// <summary>
        /// Sent every frame by the owning client while on-station (remote client only).
        /// Applies altitude offset and boost state to the server-side AC130FlyBehaviour.
        /// </summary>
        public void ServerSetFlightInput(float altitudeOffset, bool boosting)
        {
            if (!_serverSessionActive || _serverGunship == null)
                return;

            if (_serverFlyBehaviour == null)
                return;

            _serverFlyBehaviour.altitude = ModConfig.AC130.Altitude.Value + altitudeOffset;
            _serverFlyBehaviour.orbitSpeed = boosting
                ? ModConfig.AC130.OrbitSpeed.Value * ModConfig.AC130.BoostMultiplier.Value
                : ModConfig.AC130.OrbitSpeed.Value;
        }

        /// <summary>
        /// Sent every frame by the owning client while LocalMaydayActive is true.
        /// Forwards keyboard input so the server-side AC130MaydayBehaviour can apply
        /// player pull and roll to the authoritative dive physics.
        /// diveInfluence: -1 = pull up, +1 = push down.
        /// rollInfluence: -1 = roll left, +1 = roll right.
        /// </summary>
        public void ServerSetMaydayInput(float diveInfluence, float rollInfluence)
        {
            if (!_serverSessionActive || _serverGunship == null)
                return;

            if (_serverMaydayBehaviour == null)
                return;

            _serverMaydayBehaviour.ExternalDiveInfluence = diveInfluence;
            _serverMaydayBehaviour.ExternalRollInfluence = rollInfluence;
        }

        // ================================================================
        //  Server → Client
        // ================================================================

        public void ClientBeginAC130(uint gunshipNetId, Vector3 orbitCenter)
        {
            StartCoroutine(
                RunLocalSession(GetComponent<PlayerInventory>(), gunshipNetId, orbitCenter)
            );
        }

        public void ClientEndAC130()
        {
            _forceEnd = true;
            ApplyCoffeeMovementSpeed();
        }

        public void ClientBeginMayday(uint gunshipNetId)
        {
            if (!NetworkClient.spawned.TryGetValue(gunshipNetId, out var ni) || ni == null)
            {
                IssaPluginPlugin.Log.LogError("[Mayday] gunshipIdentity not found in spawned.");
                return;
            }

            _maydayTriggered = true;

            var gunship = ni.gameObject;
            var mayday =
                gunship.GetComponent<AC130MaydayBehaviour>()
                ?? gunship.AddComponent<AC130MaydayBehaviour>();
            mayday.IsLocalPlayer = true;

            // Explicitly initialise the cockpit camera and alarm now that IsLocalPlayer
            // is true. This cannot be done in Start() because on a listen server the
            // component is added by the server before this RPC runs, so Start() fires
            // with IsLocalPlayer=false and skips the camera/alarm setup.
            mayday.BeginAsLocalPlayer();

            // Make the cockpit camera available to overlays (e.g. PlayerBoxOverlay)
            // so they can project world positions correctly during the mayday sequence.
            LocalGunshipCamera = mayday.CockpitCamera;
            LocalMaydayActive = true;
            AC130Overlay.SetMaydayActive(true);

            IssaPluginPlugin.Log.LogInfo("[Mayday] Cockpit cinematic started on owning client.");
        }

        public void ClientEndMayday()
        {
            LocalMaydayActive = false;
            LocalGunshipCamera = null; // cockpit cam is also destroyed with the gunship
            LocalSessionActive = false;
            AC130Overlay.SetMaydayActive(false);
            InputManager.Controls.Gameplay.Enable();
            IssaPluginPlugin.Log.LogInfo("[Mayday] Client mayday ended.");
        }

        public void ClientAC130Busy()
        {
            IssaPluginPlugin.Log.LogInfo("[AC130] AC130 is already in use.");
            AC130DeployPrompt.ShowNotice("An AC-130 is already in the air.");
        }

        // ================================================================
        //  Local session — runs only on the owning client
        // ================================================================

        private IEnumerator RunLocalSession(
            PlayerInventory inventory,
            uint gunshipNetId,
            Vector3 orbitCenter
        )
        {
            LocalSessionActive = true;
            _forceEnd = false;
            _maydayTriggered = false;
            InputManager.Controls.Gameplay.Disable();

            // Skip one frame so wasPressedThisFrame on the activation key
            // doesn't immediately trigger fly-in cancel / mayday checks.
            yield return null;

            GameObject gunshipGo = null;
            yield return StartCoroutine(WaitForGunshipSync(gunshipNetId, go => gunshipGo = go));

            var session = new AC130Session(inventory, gunshipGo, orbitCenter);

            yield return StartCoroutine(PhaseFlyIn(session));

            if (_forceEnd && !_maydayTriggered)
            {
                EndSessionEarly(session);
                yield break;
            }

            if (_maydayTriggered)
            {
                yield return StartCoroutine(HandleSessionMayday(session));
                yield break;
            }

            yield return StartCoroutine(PhaseOnStation(session));

            if (_maydayTriggered)
            {
                yield return StartCoroutine(HandleSessionMayday(session));
                yield break;
            }

            EndSessionNormal(session);
        }

        // ================================================================
        //  Session phase coroutines
        // ================================================================

        /// <summary>
        /// Waits up to 2 s for Mirror to sync the gunship NetworkIdentity to this
        /// client, then delivers the resolved GameObject via <paramref name="onReady"/>.
        /// </summary>
        private IEnumerator WaitForGunshipSync(uint gunshipNetId, System.Action<GameObject> onReady)
        {
            float waited = 0f;
            NetworkIdentity identity = null;
            while (!NetworkClient.spawned.TryGetValue(gunshipNetId, out identity) && waited < 2f)
            {
                waited += Time.deltaTime;
                yield return null;
            }

            if (identity == null)
                IssaPluginPlugin.Log.LogError(
                    "[AC130] Gunship still null after waiting — camera will not activate."
                );

            onReady(identity?.gameObject);
        }

        /// <summary>
        /// Phase 1: Cinematic fly-in.
        /// Sets up the OrbitModule follow-cam and loops until the gunship arrives,
        /// the player cancels (sets <see cref="_forceEnd"/>), or mayday fires.
        /// </summary>
        private IEnumerator PhaseFlyIn(AC130Session session)
        {
            if (session.FlyComp == null && session.GunshipVisual == null)
                yield break;

            if (session.OrbitModule != null)
            {
                session.OrbitModule.SetSubject(session.PivotGo.transform);
                session.OrbitModule.SetPitch(ModConfig.AC130.CameraPitch.Value);
                session.OrbitModule.SetDistanceAddition(ModConfig.AC130.CameraDistance.Value);
                session.OrbitModule.disablePhysics = true;
            }

            IssaPluginPlugin.Log.LogInfo("[AC130] Fly-in phase started.");

            bool hasFlyComp = session.FlyComp != null;
            float estimatedFlyInTime =
                ModConfig.AC130.ApproachDistance.Value / ModConfig.AC130.ApproachSpeed.Value;
            float flyInElapsed = 0f;

            while (!_forceEnd && !_maydayTriggered)
            {
                bool arrived = hasFlyComp
                    ? session.FlyComp.HasArrived
                    : flyInElapsed >= estimatedFlyInTime;
                if (arrived)
                    break;

                if (Keyboard.current != null && Keyboard.current[Key.Space].wasPressedThisFrame)
                {
                    IssaPluginPlugin.Log.LogInfo("[AC130] Fly-in cancelled by player.");
                    _forceEnd = true;
                    yield break;
                }

                CheckMaydayHotkey();

                if (session.GunshipVisual != null)
                    session.PivotGo.transform.position = session.GunshipVisual.transform.position;
                session.OrbitModule?.ForceUpdateModule();
                flyInElapsed += Time.deltaTime;
                yield return null;
            }

            IssaPluginPlugin.Log.LogInfo("[AC130] Fly-in complete.");
        }

        /// <summary>
        /// Phase 2: On-station gunship control. Runs until the session timer
        /// expires, the player exits early, or mayday is triggered.
        /// </summary>
        private IEnumerator PhaseOnStation(AC130Session session)
        {
            session.BeginGunshipView();
            LocalGunshipCamera = session.GunshipCam?.Camera;

            while (session.Elapsed < session.Duration && !_forceEnd && !_maydayTriggered)
            {
                TickOnStationTimers(session);

                var keyboard = Keyboard.current;
                var mouse = Mouse.current;

                if (keyboard != null && keyboard[Key.Space].wasPressedThisFrame)
                {
                    IssaPluginPlugin.Log.LogInfo("[AC130] Player exited early.");
                    break;
                }

                HandleModeSwitch(session, keyboard);
                CheckMaydayHotkey();
                AC130Item.HandleFlight(keyboard, session);
                SendFlightInputIfNeeded(session, keyboard);

                session.GunshipCam?.UpdateLook();
                AC130Item.HandleZoom(mouse, session);

                Vector3 gunshipPos = ComputeGunshipPos(session);
                var (crosshairWorld, aimDirection) = ComputeAim(session, gunshipPos);

                UpdateOverlay(session, crosshairWorld);
                HandleFire(session, mouse, aimDirection, crosshairWorld);

                yield return null;
            }
        }

        // ================================================================
        //  On-station per-frame helpers
        // ================================================================

        private void TickOnStationTimers(AC130Session session)
        {
            session.Elapsed += Time.deltaTime;
            session.Cooldown -= Time.deltaTime;
            if (session.HeavyCooldown > 0f)
                session.HeavyCooldown -= Time.deltaTime;

            if (!session.HeavyReloading)
                return;

            session.HeavyReloadTimer -= Time.deltaTime;
            if (session.HeavyReloadTimer <= 0f)
            {
                session.HeavyShotsLeft = session.HeavyMaxShots;
                session.HeavyReloading = false;
                IssaPluginPlugin.Log.LogInfo("[AC130] Heavy rocket reloaded.");
            }
        }

        private static void HandleModeSwitch(AC130Session session, Keyboard keyboard)
        {
            if (keyboard == null)
                return;

            if (keyboard[Key.Digit1].wasPressedThisFrame)
            {
                session.HeavyMode = false;
                IssaPluginPlugin.Log.LogInfo("[AC130] Switched to regular rockets.");
            }

            if (keyboard[Key.Digit2].wasPressedThisFrame)
            {
                session.HeavyMode = true;
                IssaPluginPlugin.Log.LogInfo("[AC130] Switched to big shot.");
            }
        }

        /// <summary>
        /// On a remote client FlyComp is null, so HandleFlight cannot reach the
        /// server-side AC130FlyBehaviour. Forwards altitude and boost state at up
        /// to 20 Hz so the server applies them authoritatively.
        /// No-op on a listen server where FlyComp is the same instance.
        /// </summary>
        private void SendFlightInputIfNeeded(AC130Session session, Keyboard keyboard)
        {
            if (session.FlyComp != null)
                return;

            bool boosting = keyboard != null && keyboard[Key.LeftShift].isPressed;
            bool flightChanged =
                Mathf.Abs(session.AltitudeOffset - _lastAltitudeOffset) > 0.05f
                || boosting != _lastBoosting;

            _flightInputSendTimer -= Time.deltaTime;

            if (!flightChanged && _flightInputSendTimer > 0f)
                return;

            NetworkClient.Send(
                new AC130FlightInputMessage
                {
                    AltitudeOffset = session.AltitudeOffset,
                    Boosting = boosting,
                }
            );
            _lastAltitudeOffset = session.AltitudeOffset;
            _lastBoosting = boosting;
            _flightInputSendTimer = InputSendInterval;
        }

        private static Vector3 ComputeGunshipPos(AC130Session session)
        {
            float currentAngle =
                session.FlyComp != null
                    ? session.FlyComp.currentAngle
                    : session.Elapsed * session.BaseOrbitSpeed;

            return AC130Helpers.OrbitPosition(
                session.OrbitCenter,
                currentAngle,
                session.OrbitRadius,
                session.Altitude + session.AltitudeOffset
            );
        }

        /// <summary>
        /// Raycasts from the gunship camera to find the crosshair world position and
        /// computes the aim direction from the authoritative gunship position.
        /// Falls back to straight down if no camera is active.
        /// </summary>
        private static (Vector3 crosshairWorld, Vector3 aimDirection) ComputeAim(
            AC130Session session,
            Vector3 gunshipPos
        )
        {
            var cam = session.GunshipCam?.Camera;
            if (cam == null)
                return (gunshipPos, Vector3.down);

            Vector3 camPos = cam.transform.position;
            Vector3 camForward = cam.transform.forward;

            Vector3 crosshairWorld = Physics.Raycast(
                camPos,
                camForward,
                out RaycastHit hit,
                5000f,
                ItemHelper.GroundLayerMask
            )
                ? hit.point
                : AC130Item.ProjectAimToGround(camPos, camForward);

            // Use the actual synced gunship position as the aim origin so the
            // direction doesn't drift on remote clients whose orbit angle is only
            // an estimate — see original inline comment for full explanation.
            Vector3 aimOrigin =
                session.GunshipVisual != null
                    ? session.GunshipVisual.transform.position
                    : gunshipPos;

            return (crosshairWorld, (crosshairWorld - aimOrigin).normalized);
        }

        private static void UpdateOverlay(AC130Session session, Vector3 crosshairWorld)
        {
            AC130Overlay.UpdateAimInfo(crosshairWorld, session.Elapsed, session.Duration);

            float reloadProgress = session.HeavyReloading
                ? 1f - (session.HeavyReloadTimer / session.HeavyReloadTime)
                : 1f;
            AC130Overlay.UpdateHeavyRocketInfo(
                session.HeavyMode,
                session.HeavyShotsLeft,
                session.HeavyMaxShots,
                session.HeavyReloading,
                reloadProgress
            );
        }

        private void HandleFire(
            AC130Session session,
            Mouse mouse,
            Vector3 aimDirection,
            Vector3 crosshairWorld
        )
        {
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
                return;

            if (session.HeavyMode)
                TryFireHeavy(session, aimDirection, crosshairWorld);
            else
                TryFireRegular(session, aimDirection, crosshairWorld);
        }

        private void TryFireHeavy(
            AC130Session session,
            Vector3 aimDirection,
            Vector3 crosshairWorld
        )
        {
            if (session.HeavyCooldown > 0f || session.HeavyReloading || session.HeavyShotsLeft <= 0)
                return;

            NetworkClient.Send(
                new AC130FireMessage { AimDirection = aimDirection, IsHeavy = true }
            );
            session.HeavyCooldown = session.HeavyFireCooldown;
            session.HeavyShotsLeft--;

            if (session.HeavyShotsLeft <= 0)
            {
                session.HeavyReloading = true;
                session.HeavyReloadTimer = session.HeavyReloadTime;
                IssaPluginPlugin.Log.LogInfo("[AC130] Heavy rocket out of ammo — reloading.");
            }

            session.GunshipCam?.TriggerFireShake();
            IssaPluginPlugin.Log.LogInfo(
                $"[AC130] Big shot fired toward {crosshairWorld}. Shots left: {session.HeavyShotsLeft}"
            );
        }

        private void TryFireRegular(
            AC130Session session,
            Vector3 aimDirection,
            Vector3 crosshairWorld
        )
        {
            if (session.Cooldown > 0f)
                return;

            NetworkClient.Send(
                new AC130FireMessage { AimDirection = aimDirection, IsHeavy = false }
            );
            session.Cooldown = session.FireCooldown;
            session.GunshipCam?.TriggerFireShake();
            IssaPluginPlugin.Log.LogDebug($"[AC130] Rocket fired toward {crosshairWorld}.");
        }

        // ================================================================
        //  Session end / mayday helpers
        // ================================================================

        /// <summary>
        /// Handles mayday from either the fly-in or on-station phase.
        /// Cleans up the session, waits for the mayday sequence to finish,
        /// then restores movement speed.
        /// </summary>
        private IEnumerator HandleSessionMayday(AC130Session session)
        {
            session.CleanupForMayday();
            LocalGunshipCamera = null;
            yield return WaitForMaydayEnd();
            ApplyCoffeeMovementSpeed();
        }

        /// <summary>Player cancelled during fly-in — end immediately, no coffee boost.</summary>
        private void EndSessionEarly(AC130Session session)
        {
            session.Cleanup();
            LocalGunshipCamera = null;
            LocalSessionActive = false;
            NetworkClient.Send(new AC130EndMessage());
        }

        /// <summary>Normal timeout or early-exit during on-station — fly out, apply boost.</summary>
        private void EndSessionNormal(AC130Session session)
        {
            session.Cleanup();
            LocalGunshipCamera = null;
            LocalSessionActive = false;
            NetworkClient.Send(new AC130EndMessage());
            IssaPluginPlugin.Log.LogInfo("[AC130] Session ended, gunship flying out.");
            ApplyCoffeeMovementSpeed();
        }

        private void CheckMaydayHotkey()
        {
            if (!ModConfig.AC130.MaydayEnabled.Value)
                return;

            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard[ModConfig.AC130.MaydayKey.Value].wasPressedThisFrame)
            {
                IssaPluginPlugin.Log.LogInfo("[AC130] Manual mayday hotkey pressed.");
                NetworkClient.Send(new AC130TriggerMaydayMessage());
            }
        }

        private IEnumerator WaitForMaydayEnd()
        {
            while (LocalMaydayActive)
                yield return null;
        }

        internal static void ApplyCoffeeMovementSpeed()
        {
            if (!ModConfig.AC130.ApplyCoffeeBoostAfterwards.Value)
                return;

            // Give players a speed boost.
            var playerMovement = GameManager.LocalPlayerMovement;
            if (playerMovement != null)
            {
                playerMovement.StartCoroutine(CoApplyCoffeeMovementSpeed(playerMovement));
            }
        }

        internal static IEnumerator CoApplyCoffeeMovementSpeed(PlayerMovement playerMovement)
        {
            yield return new WaitForSeconds(1);
            playerMovement.InformDrankCoffee();
            playerMovement.InformDrankCoffee();
            playerMovement.InformDrankCoffee();
        }

        // ================================================================
        //  Server: mayday
        // ================================================================

        private void ServerBeginMayday()
        {
            IssaPluginPlugin.Log.LogInfo(
                $"[AC130] ServerBeginMayday: session={_serverSessionActive}, "
                    + $"gunship={_serverGunship != null}, "
                    + $"isServer={NetworkServer.active}, "
                    + $"isOwned={isOwned}"
            );

            if (_serverGunship == null)
            {
                IssaPluginPlugin.Log.LogWarning(
                    $"[AC130] ServerBeginMayday guard hit — aborting. "
                        + $"session={_serverSessionActive}, gunship={_serverGunship != null}"
                );
                return;
            }

            if (_serverTimeout != null)
            {
                StopCoroutine(_serverTimeout);
                _serverTimeout = null;
            }

            // Stop normal flight — mayday takes over movement.
            // Capture orbitCenter BEFORE destroying the fly component.
            Vector3 orbitCenter =
                _serverFlyBehaviour != null
                    ? _serverFlyBehaviour.orbitCenter
                    : _serverGunship.transform.position;
            if (_serverFlyBehaviour != null)
            {
                _serverFlyBehaviour.OnExternallyDestroyed = null; // prevent re-entry
                Object.Destroy(_serverFlyBehaviour);
                _serverFlyBehaviour = null;
            }

            var gunshipIdentity = _serverGunship.GetComponent<NetworkIdentity>();

            // Add the authoritative mayday driver on the server.
            _serverMaydayBehaviour = _serverGunship.AddComponent<AC130MaydayBehaviour>();
            _serverMaydayBehaviour.IsLocalPlayer = false;
            _serverMaydayBehaviour.OrbitCenter = orbitCenter;
            _serverMaydayBehaviour.OnImpact = () =>
                ServerHandleMaydayImpact(_serverGunship.transform.position);

            // Owning client gets the cockpit camera.
            if (_serverSessionActive)
            {
                connectionToClient.Send(
                    new AC130BeginMaydayClientMessage { GunshipNetId = gunshipIdentity.netId }
                );
            }

            // All other clients get smoke trail.
            NetworkServer.SendToAll(
                new AC130MaydayVfxMessage { GunshipNetId = gunshipIdentity.netId }
            );

            IssaPluginPlugin.Log.LogInfo("[AC130] Server mayday sequence started.");
        }

        private void ServerHandleMaydayImpact(Vector3 impactPos)
        {
            IssaPluginPlugin.Log.LogInfo($"[Mayday] Impact at {impactPos}.");

            // VFX, screen shake, and audio on all clients via NetworkMessage.
            NetworkServer.SendToAll(new AC130MaydayImpactMessage { ImpactPos = impactPos });

            ServerSpawnImpactRocket(impactPos);

            if (_serverGunship != null)
            {
                Object.Destroy(_serverGunship);
                _serverGunship = null;
            }

            _serverMaydayBehaviour = null;
            _serverSessionActive = false;
            ReleaseGlobalLock();
            connectionToClient.Send(new AC130EndMaydayClientMessage());
        }

        private void ServerSpawnImpactRocket(Vector3 position)
        {
            var inventory = GetComponent<PlayerInventory>();
            if (inventory == null)
                return;

            var rocket = Object.Instantiate(
                GameManager.ItemSettings.RocketPrefab,
                position,
                Quaternion.identity
            );

            if (rocket == null)
            {
                IssaPluginPlugin.Log.LogError(
                    "[AC130NetworkBridge] Rocket prefab failed to instantiate."
                );
                return;
            }

            // Prevent this rocket from being assigned homing behaviour.
            rocket.gameObject.AddComponent<CustomSpawnedRocket>();

            var itemUseId = new ItemUseId(
                inventory.PlayerInfo.PlayerId.Guid,
                int.MaxValue,
                ItemType.RocketLauncher,
                false
            );

            rocket.ServerInitialize(inventory.PlayerInfo, null, itemUseId);
            NetworkServer.Spawn(rocket.gameObject, (NetworkConnectionToClient)null);
            ExplosionScaler.Register(rocket, ModConfig.AC130.MaydayExplosionScale.Value);
            AC130Item.ServerExplodeRocket(rocket);
        }

        // ================================================================
        //  Server internals
        // ================================================================

        internal static Vector3 ComputeRaisedOrbitCenter(Vector3 playerPos) =>
            ComputeRaisedOrbitCenter(playerPos, ModConfig.AC130.OrbitRadius.Value);

        /// <summary>
        /// Map centre raised so the orbit ring clears the highest ground along it.
        /// </summary>
        internal static Vector3 ComputeRaisedOrbitCenter(Vector3 playerPos, float orbitRadius)
        {
            Vector3 orbitCenter = AC130Helpers.ComputeMapCenter(playerPos);

            // Raise the orbit base so the whole ring clears terrain. The centre comes
            // from the hole/tee landmarks, which carry a real ground height, but the
            // gunship flies at OrbitRadius away from it — on hilly maps the ring can
            // cross ground much higher than the centre sits. OrbitPosition adds the
            // configured altitude to centre.y, so centre.y must stay a ground height.
            orbitCenter.y = TerrainHeight.HighestGroundOnRing(orbitCenter, orbitRadius);
            return orbitCenter;
        }

        /// <summary>
        /// Clears the autonomous session's shooter-state and lock. The session itself
        /// destroys the gunship. Only this bridge's lock is released.
        /// </summary>
        internal void EndAutonomousSideState()
        {
            ServerBroadcastShooterState(false);
            GlobalSessionLock<AC130NetworkBridge>.Release(this);
        }

        /// <summary>
        /// Impact blast for an autonomous crash. Does not destroy the gunship,
        /// release the lock, or close a cockpit — the session owns those.
        /// </summary>
        internal void ServerAutonomousImpact(Vector3 impactPos)
        {
            NetworkServer.SendToAll(new AC130MaydayImpactMessage { ImpactPos = impactPos });
            ServerSpawnImpactRocket(impactPos);
        }

        /// <summary>
        /// Instantiates, configures, and network-spawns the AC-130 gunship prefab
        /// using the piloted flight settings.
        /// Returns the spawned GameObject, or null if the prefab is unavailable.
        /// </summary>
        internal static GameObject SpawnGunship(Vector3 orbitCenter) =>
            SpawnGunship(
                orbitCenter,
                ModConfig.AC130.Altitude.Value,
                ModConfig.AC130.OrbitRadius.Value,
                ModConfig.AC130.OrbitSpeed.Value,
                ModConfig.AC130.ApproachDistance.Value,
                ModConfig.AC130.ApproachSpeed.Value,
                (int)ModConfig.AC130.HitsToMayday.Value
            );

        internal static GameObject SpawnGunship(
            Vector3 orbitCenter,
            float altitude,
            float orbitRadius,
            float orbitSpeed,
            float approachDistance,
            float approachSpeed,
            int hitsToMayday
        )
        {
            if (AssetLoader.AC130Prefab == null)
            {
                IssaPluginPlugin.Log.LogWarning(
                    "[AC130] AC130 prefab not loaded — session will run without visual."
                );
                return null;
            }

            float startAngle = 0f;

            Vector3 orbitEntry = AC130Helpers.OrbitPosition(
                orbitCenter,
                startAngle,
                orbitRadius,
                altitude
            );
            Vector3 approachDir = AC130Helpers.OrbitTangent(startAngle);
            Vector3 spawnPos = orbitEntry - approachDir * approachDistance;

            var ac130GameObj = Object.Instantiate(
                AssetLoader.AC130Prefab,
                spawnPos,
                Quaternion.LookRotation(approachDir, Vector3.up)
            );

            // NetworkIdentity (with stable assetId) is baked into AC130Prefab in AssetLoader.
            // AC130ClientSetup.Awake() (on the prefab) already adds Entity, LockOnTarget,
            // and AC130GunshipMarker during Instantiate — add runtime-only components after.

            // AC130HitReceiver (CustomHittable) needs Entity in its Awake;
            // Entity was already added by AC130ClientSetup.Awake() during Instantiate above.
            var hitReceiver = ac130GameObj.AddComponent<AC130HitReceiver>();
            hitReceiver.SetHitsRequired(hitsToMayday);

            var flyComp = ac130GameObj.AddComponent<AC130FlyBehaviour>();
            flyComp.orbitCenter = orbitCenter;
            flyComp.orbitRadius = orbitRadius;
            flyComp.altitude = altitude;
            flyComp.orbitSpeed = orbitSpeed;
            flyComp.currentAngle = startAngle;
            flyComp.flyTarget = orbitEntry;
            flyComp.flySpeed = approachSpeed;
            flyComp.mode = AC130FlightMode.FlyIn;

            ItemHelper.SetLayerRecursive(ac130GameObj, GameManager.LayerSettings.HittablesLayer);

            // Spawn AFTER all setup so Start() fires post-Spawn, not pre-Spawn.
            NetworkServer.Spawn(ac130GameObj);

            IssaPluginPlugin.Log.LogInfo(
                $"[AC130] Gunship spawned at approach distance {approachDistance:F0}m."
            );

            return ac130GameObj;
        }

        private IEnumerator ServerTimeoutRoutine()
        {
            yield return new WaitForSeconds(ModConfig.AC130.Duration.Value + 5f);
            if (_serverSessionActive)
                EndServerSession();
        }

        private void EndServerSession()
        {
            if (!_serverSessionActive)
                return;

            if (_serverTimeout != null)
            {
                StopCoroutine(_serverTimeout);
                _serverTimeout = null;
            }

            _serverSessionActive = false;
            ReleaseGlobalLock();
            connectionToClient.Send(new AC130EndClientMessage());

            // Begin fly-out instead of immediately destroying the gunship.
            // AC130FlyBehaviour.UpdateFlyOut() will call Object.Destroy once it
            // travels FlyOutDestroyDistance — Mirror propagates that to all clients.
            // Clear the destruction callback first so the normal fly-out doesn't
            // accidentally trigger a mayday.
            if (_serverFlyBehaviour != null)
            {
                _serverFlyBehaviour.OnExternallyDestroyed = null;
                _serverFlyBehaviour.BeginFlyOut();
                // Do NOT null _serverFlyBehaviour here — if a rocket hits during fly-out
                // ServerBeginMayday still needs orbitCenter from it. The field becomes
                // fake-null when the gunship self-destructs, or is nulled by ServerBeginMayday
                // itself (line 793) or ForceServerCleanup.
            }
            else if (_serverGunship != null)
            {
                // No fly component (prefab not loaded or already removed) — fall back.
                NetworkServer.Destroy(_serverGunship);
                _serverGunship = null;
            }

            // Do NOT null _serverGunship here. Keep the reference alive so that
            // ServerBeginMayday can still fire if a rocket hits during fly-out.
            // Unity's fake-null makes _serverGunship == null automatically once
            // the gameObject is destroyed at the end of the fly-out path.
            IssaPluginPlugin.Log.LogInfo("[AC130] Server session ended — gunship flying out.");
        }

        public override void ServerHoleCleanup()
        {
            if (_serverSessionActive)
                ForceServerCleanup();

            _autonomousSession?.EndForHoleChange();
        }

        public override void ClientHoleCleanup() // Runs on client
        {
            AC130DeployPrompt.Hide();

            if (LocalSessionActive)
                _forceEnd = true;

            // Belt and braces for the AC130 rocket-speed tracking, which is global
            // rather than per-player state. Every server path that ends a session already
            // broadcasts the shooter as inactive, but a client that joined mid-session,
            // or one whose end-broadcast was lost, could still hold a stale entry. A hole
            // change ends all sessions, so the set is empty by definition here. This
            // method runs once per hole on the local player's bridge on every peer.
            AC130RocketSpeed.Clear();
        }

        private void ForceServerCleanup()
        {
            if (_serverTimeout != null)
            {
                StopCoroutine(_serverTimeout);
                _serverTimeout = null;
            }

            if (_serverGunship != null)
            {
                NetworkServer.Destroy(_serverGunship);
                _serverGunship = null;
            }

            _serverFlyBehaviour = null;
            _serverMaydayBehaviour = null;
            _serverSessionActive = false;
            ReleaseGlobalLock();
        }

        /// <summary>
        /// Tells every peer whether this player's rockets should currently be treated as
        /// AC130 rockets, which is how the per-peer speed override recognises them.
        /// See <see cref="AC130RocketSpeed"/>.
        ///
        /// The host does not receive its own SendToAll, so the local set is updated
        /// directly as well.
        /// </summary>
        internal void ServerBroadcastShooterState(bool active, float rocketSpeedMultiplier = 1f)
        {
            AC130RocketSpeed.SetShooterActive(netId, active, rocketSpeedMultiplier);
            NetworkServer.SendToAll(
                new AC130ShooterStateMessage
                {
                    ShooterNetId = netId,
                    Active = active,
                    RocketSpeedMultiplier = rocketSpeedMultiplier,
                }
            );
        }

        /// Releases the global one-at-a-time session lock. Every server-side path that
        /// ends a session funnels through here, so the shooter-state broadcast that
        /// closes out the speed override is sent from here too — that way a session
        /// ended by timeout, mayday, early exit, or hole cleanup cannot leave a stale
        /// entry behind on any peer.
        private void ReleaseGlobalLock()
        {
            ServerBroadcastShooterState(false);
            GlobalSessionLock<AC130NetworkBridge>.Release();
        }

        public static void ForceReleaseGlobalLock()
        {
            IssaPluginPlugin.Log.LogWarning(
                "[AC130] ForceReleaseGlobalLock called — resetting session state."
            );
            GlobalSessionLock<AC130NetworkBridge>.Release();
        }
    }
}
