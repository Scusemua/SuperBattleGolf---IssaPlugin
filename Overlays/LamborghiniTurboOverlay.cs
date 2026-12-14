using IssaPlugin.Items;
using UnityEngine;

namespace IssaPlugin.Overlays
{
    public class LamborghiniTurboOverlay : MonoBehaviour
    {
        public static LamborghiniTurboOverlay Instance { get; private set; }

        private Texture2D _barBgTexture;
        private Texture2D _barFillTexture;
        private int _cachedBarW = -1;

        private static readonly Color FillColor = new Color(0.1f, 0.6f, 1.0f, 0.9f);
        private static readonly Color BgColor = new Color(0f, 0f, 0f, 0.55f);

        private GUIStyle _labelStyle;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            DestroyBarTextures();
        }

        private static LamborghiniMarker GetActiveMarker()
        {
            var local = GameManager.LocalPlayerInfo;
            if (local == null) return null;
            var seat = local.ActiveGolfCartSeat;
            if (!seat.IsValid() || seat.seat != 0) return null;
            return seat.golfCart?.GetComponent<LamborghiniMarker>();
        }

        private void OnGUI()
        {
            var marker = GetActiveMarker();
            if (marker == null || marker.TurboFuelMax <= 0f) return;

            int barWInt = (int)EffectBarLayout.GetBarWidth();
            if (barWInt != _cachedBarW)
                RebuildBarTextures(barWInt);

            if (_barBgTexture == null || _barFillTexture == null) return;

            float fraction = Mathf.Clamp01(marker.TurboFuelRemaining / marker.TurboFuelMax);

            float barW = EffectBarLayout.GetBarWidth();
            float barH = EffectBarLayout.BarHeight;
            float barX = EffectBarLayout.GetBarX();

            int slot =
                (FreezeItem.IsFrozen ? 1 : 0)
                + (LowGravityItem.IsActive ? 1 : 0)
                + (WindStormOverlay.IsActive ? 1 : 0)
                + (NightOverlay.IsActive ? 1 : 0)
                + (JetpackOverlay.IsEquippedLocally ? 1 : 0);
            float barY = EffectBarLayout.GetBarY(slot);

            GUI.DrawTexture(new Rect(barX, barY, barW, barH), _barBgTexture);

            GUI.BeginGroup(new Rect(barX, barY, barW * fraction, barH));
            GUI.DrawTexture(new Rect(0, 0, barW, barH), _barFillTexture);
            GUI.EndGroup();

            _labelStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
            };
            _labelStyle.normal.textColor = Color.white;

            string label = $"Turbo  {marker.TurboFuelRemaining:F1}s";
            GUI.Label(new Rect(barX, barY, barW, barH), label, _labelStyle);
        }

        private void RebuildBarTextures(int barW)
        {
            DestroyBarTextures();
            int barH = (int)EffectBarLayout.BarHeight;
            int radius = barH / 3;
            _barBgTexture = GenerateRoundedRectTexture(barW, barH, radius, BgColor);
            _barFillTexture = GenerateRoundedRectTexture(barW, barH, radius, FillColor);
            _cachedBarW = barW;
        }

        private void DestroyBarTextures()
        {
            if (_barBgTexture != null)
            {
                Destroy(_barBgTexture);
                _barBgTexture = null;
            }
            if (_barFillTexture != null)
            {
                Destroy(_barFillTexture);
                _barFillTexture = null;
            }
            _cachedBarW = -1;
        }

        private static Texture2D GenerateRoundedRectTexture(int w, int h, int radius, Color color)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color[w * h];

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = IsInsideRoundedRect(x, y, w, h, radius) ? color : Color.clear;

            tex.SetPixels(pixels);
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            return tex;
        }

        private static bool IsInsideRoundedRect(int x, int y, int w, int h, int r)
        {
            bool inLeftZone = x < r;
            bool inRightZone = x >= w - r;
            bool inTopZone = y < r;
            bool inBotZone = y >= h - r;

            if (!((inLeftZone || inRightZone) && (inTopZone || inBotZone)))
                return true;

            int cx = inLeftZone ? r : (w - 1 - r);
            int cy = inTopZone ? r : (h - 1 - r);

            float dx = x - cx;
            float dy = y - cy;
            return dx * dx + dy * dy <= r * r;
        }
    }
}
