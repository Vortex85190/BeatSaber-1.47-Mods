using System;

namespace BeatVoiceChat.Audio
{
    /// <summary>
    /// Fast G.711 mu-law codec (float [-1, 1] <-> 8-bit mu-law byte).
    /// Cuts voice bandwidth by 50% compared to 16-bit PCM with negligible CPU cost.
    /// </summary>
    internal static class MuLawCodec
    {
        private const int Bias = 0x84;
        private const int Clip = 32635;
        private static readonly short[] DecodeTable = BuildDecodeTable();

        private static short[] BuildDecodeTable()
        {
            var table = new short[256];
            for (int i = 0; i < 256; i++)
            {
                int mu = ~i;
                int sign = (mu & 0x80) != 0 ? -1 : 1;
                int exponent = (mu >> 4) & 0x07;
                int mantissa = mu & 0x0F;
                int sample = ((mantissa << 3) + Bias) << exponent;
                sample -= Bias;
                table[i] = (short)(sign * sample);
            }
            return table;
        }

        public static byte EncodeSample(float sample)
        {
            int pcm = (int)Math.Clamp(sample * 32767f, -32768f, 32767f);
            int sign = (pcm >> 8) & 0x80;
            if (sign != 0) pcm = -pcm;
            if (pcm > Clip) pcm = Clip;
            pcm += Bias;

            int exponent = 7;
            for (int expMask = 0x4000; (pcm & expMask) == 0 && exponent > 0; exponent--, expMask >>= 1) { }

            int mantissa = (pcm >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        public static float DecodeSample(byte muLawByte)
        {
            return DecodeTable[muLawByte] / 32768f;
        }

        public static void Encode(ReadOnlySpan<float> input, byte[] output, int offset, int count)
        {
            for (int i = 0; i < count; i++)
            {
                output[offset + i] = EncodeSample(input[i]);
            }
        }

        public static void Decode(byte[] input, int offset, int count, float[] output)
        {
            for (int i = 0; i < count; i++)
            {
                output[i] = DecodeTable[input[offset + i]] / 32768f;
            }
        }
    }
}
