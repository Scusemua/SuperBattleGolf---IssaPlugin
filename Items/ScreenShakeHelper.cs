using System.Collections;
using System.Reflection;
using UnityEngine;

namespace IssaPlugin.Items
{
    public class ScreenShakeHelper
    {
        // ── Reflected fields on ScreenshakeSettings (private auto-property backing fields) ───

        public static readonly FieldInfo ShakeDurationField = typeof(ScreenshakeSettings).GetField(
            "<Duration>k__BackingField",
            BindingFlags.NonPublic | BindingFlags.Instance
        );

        public static readonly FieldInfo ShakePositionCurveField =
            typeof(ScreenshakeSettings).GetField(
                "<PositionIntensityOverTime>k__BackingField",
                BindingFlags.NonPublic | BindingFlags.Instance
            );

        public static readonly FieldInfo ShakeRotationCurveField =
            typeof(ScreenshakeSettings).GetField(
                "<RotationIntensityOverTime>k__BackingField",
                BindingFlags.NonPublic | BindingFlags.Instance
            );

        private static ScreenshakeSettings _cachedSettings;

        public static void ApplyScreenShake(float intensity)
        {
            if (intensity <= 0f)
                return;

            if (_cachedSettings == null)
                _cachedSettings = ScriptableObject.CreateInstance<ScreenshakeSettings>();

            ShakeDurationField?.SetValue(_cachedSettings, 0.35f);
            ShakePositionCurveField?.SetValue(
                _cachedSettings,
                AnimationCurve.EaseInOut(0f, intensity, 1f, 0f)
            );
            ShakeRotationCurveField?.SetValue(
                _cachedSettings,
                AnimationCurve.EaseInOut(0f, intensity * 15f, 1f, 0f)
            );
            CameraModuleController.Shake(_cachedSettings);
        }
    }
}
