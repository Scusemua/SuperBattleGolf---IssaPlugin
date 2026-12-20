using Mirror;
using UnityEngine;

namespace IssaPlugin.Items
{
    // ── Client → Server ──────────────────────────────────────────────────────

    public struct MeteorShowerActivateMessage : NetworkMessage { }

    public static class MeteorShowerActivateMessageSerialization
    {
        public static void WriteMeteorShowerActivateMessage(
            NetworkWriter writer,
            MeteorShowerActivateMessage msg
        ) { }

        public static MeteorShowerActivateMessage ReadMeteorShowerActivateMessage(
            NetworkReader reader
        ) => new MeteorShowerActivateMessage();
    }

    // ── Server → All Clients ─────────────────────────────────────────────────

    public struct MeteorImpactMessage : NetworkMessage
    {
        public Vector3 Position;
        public float ExplosionVfxScale;
    }

    public static class MeteorImpactMessageSerialization
    {
        public static void WriteMeteorImpactMessage(
            NetworkWriter writer,
            MeteorImpactMessage msg
        )
        {
            writer.WriteVector3(msg.Position);
            writer.WriteFloat(msg.ExplosionVfxScale);
        }

        public static MeteorImpactMessage ReadMeteorImpactMessage(NetworkReader reader) =>
            new MeteorImpactMessage
            {
                Position = reader.ReadVector3(),
                ExplosionVfxScale = reader.ReadFloat(),
            };
    }

    // ── Server → Owning Client ───────────────────────────────────────────────

    public struct MeteorShowerBeginClientMessage : NetworkMessage
    {
        public int MeteorCount;
        public float Duration;
    }

    public static class MeteorShowerBeginClientMessageSerialization
    {
        public static void WriteMeteorShowerBeginClientMessage(
            NetworkWriter writer,
            MeteorShowerBeginClientMessage msg
        )
        {
            writer.WriteInt(msg.MeteorCount);
            writer.WriteFloat(msg.Duration);
        }

        public static MeteorShowerBeginClientMessage ReadMeteorShowerBeginClientMessage(
            NetworkReader reader
        ) =>
            new MeteorShowerBeginClientMessage
            {
                MeteorCount = reader.ReadInt(),
                Duration = reader.ReadFloat(),
            };
    }

    public struct MeteorShowerEndClientMessage : NetworkMessage { }

    public static class MeteorShowerEndClientMessageSerialization
    {
        public static void WriteMeteorShowerEndClientMessage(
            NetworkWriter writer,
            MeteorShowerEndClientMessage msg
        ) { }

        public static MeteorShowerEndClientMessage ReadMeteorShowerEndClientMessage(
            NetworkReader reader
        ) => new MeteorShowerEndClientMessage();
    }
}
