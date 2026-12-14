using UnityEngine;

namespace IssaPlugin.Items
{
    public class LamborghiniMarker : MonoBehaviour
    {
        public WheelFrictionCurve CustomForwardFriction;
        public WheelFrictionCurve CustomSidewaysFriction;
        public GameObject LamboModel;

        public float TurboFuelRemaining;
        public float TurboFuelMax;
        public bool TurboActive;
        public bool ServerTurboActive;
        public GameObject TurboVfxInstance;
    }
}
