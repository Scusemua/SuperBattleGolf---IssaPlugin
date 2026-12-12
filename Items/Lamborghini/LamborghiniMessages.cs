using Mirror;

namespace IssaPlugin.Items
{
    public struct LamborghiniSpawnRequestMessage : NetworkMessage
    {
        public int EquippedSlotIndex;
    }

    public struct LamborghiniApplyVisualsMessage : NetworkMessage
    {
        public uint CartNetId;
    }

    public static class LamborghiniMessageSerialization
    {
        public static void WriteSpawnRequest(
            NetworkWriter w,
            LamborghiniSpawnRequestMessage msg
        )
        {
            w.WriteInt(msg.EquippedSlotIndex);
        }

        public static LamborghiniSpawnRequestMessage ReadSpawnRequest(NetworkReader r) =>
            new() { EquippedSlotIndex = r.ReadInt() };

        public static void WriteApplyVisuals(
            NetworkWriter w,
            LamborghiniApplyVisualsMessage msg
        )
        {
            w.WriteUInt(msg.CartNetId);
        }

        public static LamborghiniApplyVisualsMessage ReadApplyVisuals(NetworkReader r) =>
            new() { CartNetId = r.ReadUInt() };
    }
}
