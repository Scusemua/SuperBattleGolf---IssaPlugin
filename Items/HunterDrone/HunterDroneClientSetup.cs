using UnityEngine;

namespace IssaPlugin.Items
{
    /// <summary>
    /// Baked onto the hunter drone prefab in AssetLoader so every spawned
    /// instance — server and client — gets Entity and LockOnTarget for the
    /// game's native lock-on system.
    ///
    /// Component order matters: Entity must exist before LockOnTarget.Awake()
    /// so LockOnTarget can cache AsEntity = GetComponent&lt;Entity&gt;() as non-null.
    /// </summary>
    public class HunterDroneClientSetup : MonoBehaviour
    {
        private void Awake()
        {
            var layers = GameManager.LayerSettings;
            if (layers != null)
                ItemHelper.SetLayerRecursive(gameObject, layers.HittablesLayer);

            if (gameObject.GetComponent<HunterDroneMarker>() == null)
                gameObject.AddComponent<HunterDroneMarker>();

            if (gameObject.GetComponent<Entity>() == null)
                gameObject.AddComponent<Entity>();

            if (gameObject.GetComponent<LockOnTarget>() == null)
                gameObject.AddComponent<LockOnTarget>();
        }
    }
}
