using LiteNetLib.Utils;
using MultiplayerCore.Networking.Attributes;

namespace BeatVoiceChat.Networking
{
    [PacketID("BeatVoiceChat.VoicePacket")]
    public class VoicePacket : INetSerializable
    {
        public const int MaxFrameBytes = 1024;

        public uint Sequence { get; set; }
        public ushort SampleRate { get; set; } = 16000;
        public byte[] Data { get; set; } = System.Array.Empty<byte>();
        public int DataLength { get; set; }

        public void Serialize(NetDataWriter writer)
        {
            writer.Put(Sequence);
            writer.Put(SampleRate);
            int len = DataLength > MaxFrameBytes ? MaxFrameBytes : DataLength;
            writer.Put((ushort)len);
            if (len > 0)
            {
                writer.Put(Data, 0, len);
            }
        }

        public void Deserialize(NetDataReader reader)
        {
            Sequence = reader.GetUInt();
            SampleRate = reader.GetUShort();
            int len = reader.GetUShort();
            if (len > MaxFrameBytes) len = MaxFrameBytes;
            DataLength = len;
            if (len > 0)
            {
                if (Data.Length < len)
                    Data = new byte[len];
                reader.GetBytes(Data, len);
            }
        }
    }
}
