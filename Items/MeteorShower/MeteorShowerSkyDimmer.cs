using System.Collections;
using UnityEngine;

namespace IssaPlugin.Items
{
    internal static class MeteorShowerSkyDimmer
    {
        private static float _savedAmbientIntensity;
        private static float _savedReflectionIntensity;
        private static Light _sun;
        private static float _savedSunIntensity;
        private static bool _active;
        private static Coroutine _fadeCoroutine;
        private static MonoBehaviour _host;

        public static void Begin(MonoBehaviour host, float duration)
        {
            if (_active || host == null)
                return;

            _active = true;
            _host = host;

            _savedAmbientIntensity = RenderSettings.ambientIntensity;
            _savedReflectionIntensity = RenderSettings.reflectionIntensity;

            _sun = RenderSettings.sun;
            if (_sun == null)
            {
                foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (light.type == LightType.Directional && light.isActiveAndEnabled)
                    {
                        _sun = light;
                        break;
                    }
                }
            }
            if (_sun != null)
                _savedSunIntensity = _sun.intensity;

            if (_fadeCoroutine != null)
                host.StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = host.StartCoroutine(FadeIn(duration));
        }

        public static void End()
        {
            if (!_active)
                return;

            if (_fadeCoroutine != null && _host != null)
                _host.StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = null;

            if (_host != null)
                _fadeCoroutine = _host.StartCoroutine(FadeOut());
            else
                RestoreImmediate();
        }

        public static void ForceRestore()
        {
            if (!_active)
                return;

            if (_fadeCoroutine != null && _host != null)
                _host.StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = null;

            RestoreImmediate();
        }

        private static IEnumerator FadeIn(float showerDuration)
        {
            float dimStrength = Mathf.Clamp01(ModConfig.MeteorShower.SkyDimStrength.Value);
            if (dimStrength <= 0f)
                yield break;

            float fadeDuration = Mathf.Min(1.5f, showerDuration * 0.2f);
            float targetAmbient = _savedAmbientIntensity * (1f - dimStrength);
            float targetReflection = _savedReflectionIntensity * (1f - dimStrength * 0.5f);
            float targetSun = _sun != null ? _savedSunIntensity * (1f - dimStrength * 0.6f) : 0f;

            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / fadeDuration);
                float smooth = Mathf.SmoothStep(0f, 1f, t);

                RenderSettings.ambientIntensity = Mathf.Lerp(_savedAmbientIntensity, targetAmbient, smooth);
                RenderSettings.reflectionIntensity = Mathf.Lerp(_savedReflectionIntensity, targetReflection, smooth);
                if (_sun != null)
                    _sun.intensity = Mathf.Lerp(_savedSunIntensity, targetSun, smooth);

                yield return null;
            }
        }

        private static IEnumerator FadeOut()
        {
            float fadeDuration = 2f;
            float fromAmbient = RenderSettings.ambientIntensity;
            float fromReflection = RenderSettings.reflectionIntensity;
            float fromSun = _sun != null ? _sun.intensity : _savedSunIntensity;

            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / fadeDuration);
                float smooth = Mathf.SmoothStep(0f, 1f, t);

                RenderSettings.ambientIntensity = Mathf.Lerp(fromAmbient, _savedAmbientIntensity, smooth);
                RenderSettings.reflectionIntensity = Mathf.Lerp(fromReflection, _savedReflectionIntensity, smooth);
                if (_sun != null)
                    _sun.intensity = Mathf.Lerp(fromSun, _savedSunIntensity, smooth);

                yield return null;
            }

            RestoreImmediate();
        }

        private static void RestoreImmediate()
        {
            RenderSettings.ambientIntensity = _savedAmbientIntensity;
            RenderSettings.reflectionIntensity = _savedReflectionIntensity;
            if (_sun != null)
            {
                _sun.intensity = _savedSunIntensity;
                _sun = null;
            }
            _active = false;
            _host = null;
        }
    }
}
