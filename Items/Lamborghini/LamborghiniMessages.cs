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
        public byte ColorIndex;
    }

    public struct LamborghiniTurboStartMessage : NetworkMessage
    {
        public uint CartNetId;
    }

    public struct LamborghiniTurboStopMessage : NetworkMessage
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
            w.WriteByte(msg.ColorIndex);
        }

        public static LamborghiniApplyVisualsMessage ReadApplyVisuals(NetworkReader r) =>
            new() { CartNetId = r.ReadUInt(), ColorIndex = r.ReadByte() };

        public static void WriteTurboStart(NetworkWriter w, LamborghiniTurboStartMessage msg) =>
            w.WriteUInt(msg.CartNetId);

        public static LamborghiniTurboStartMessage ReadTurboStart(NetworkReader r) =>
            new() { CartNetId = r.ReadUInt() };

        public static void WriteTurboStop(NetworkWriter w, LamborghiniTurboStopMessage msg) =>
            w.WriteUInt(msg.CartNetId);

        public static LamborghiniTurboStopMessage ReadTurboStop(NetworkReader r) =>
            new() { CartNetId = r.ReadUInt() };
    }
}
