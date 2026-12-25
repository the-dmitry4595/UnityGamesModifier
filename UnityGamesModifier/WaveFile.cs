using System;
using System.IO;
using System.Text;
using System.Threading;

namespace UnityGamesModifier;

// Pure managed decoder for games that stripped DownloadHandlerAudioClip.
// Each block contains an integral number of interleaved sample frames.
internal sealed class WaveFile
{
    internal int Channels { get; private set; }
    internal int Frequency { get; private set; }
    internal int Frames { get; private set; }

    internal static void Read(string path, CancellationToken token, Action<WaveFile, float[]> emit)
    {
        using var file = File.OpenRead(path);
        using var reader = new BinaryReader(file);
        string Tag() => Encoding.ASCII.GetString(reader.ReadBytes(4));
        if (Tag() != "RIFF") throw new InvalidDataException("Expected a RIFF file.");
        long end = reader.ReadUInt32() + 8L;
        if (Tag() != "WAVE" || end > file.Length)
            throw new InvalidDataException("Invalid or truncated WAVE file.");

        var wave = new WaveFile();
        int format = 0, bits = 0, stride = 0;
        long start = 0, length = 0;
        while (file.Position + 8 <= end)
        {
            token.ThrowIfCancellationRequested();
            string tag = Tag();
            uint size = reader.ReadUInt32();
            long next = file.Position + size;
            if (next > end) throw new InvalidDataException("Truncated WAV chunk.");
            if (tag == "fmt ")
            {
                if (size < 16) throw new InvalidDataException("Truncated WAV format.");
                format = reader.ReadUInt16();
                wave.Channels = reader.ReadUInt16();
                wave.Frequency = reader.ReadInt32();
                reader.ReadUInt32(); // byte rate
                stride = reader.ReadUInt16();
                bits = reader.ReadUInt16();
                if (format == 0xfffe && size >= 40) // WAVE_FORMAT_EXTENSIBLE
                {
                    file.Position += 8;
                    var subFormat = new Guid(reader.ReadBytes(16));
                    if (subFormat == new Guid("00000001-0000-0010-8000-00aa00389b71")) format = 1;
                    if (subFormat == new Guid("00000003-0000-0010-8000-00aa00389b71")) format = 3;
                }
            }
            else if (tag == "data" && start == 0)
            {
                start = file.Position;
                length = size;
            }
            file.Position = next + (size & 1);
        }

        if (!(format == 1 && bits is 8 or 16 or 24 or 32 || format == 3 && bits == 32))
            throw new InvalidDataException("Use PCM 8/16/24/32-bit or IEEE float 32-bit WAV.");
        int bytes = bits / 8;
        if (wave.Channels is < 1 or > 8 || wave.Frequency <= 0 ||
            stride != wave.Channels * bytes || length == 0 || length % stride != 0)
            throw new InvalidDataException("Invalid WAV format or missing sample data.");

        wave.Frames = checked((int)(length / stride));
        file.Position = start;
        const int framesPerBlock = 32768;
        for (int remaining = wave.Frames; remaining > 0; remaining -= framesPerBlock)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(remaining, framesPerBlock) * wave.Channels;
            byte[] data = reader.ReadBytes(count * bytes);
            if (data.Length != count * bytes) throw new EndOfStreamException();
            var samples = new float[count];
            for (int i = 0, j = 0; i < count; i++, j += bytes)
            {
                float value = bits switch
                {
                    8 => (data[j] - 128) / 128f,
                    16 => BitConverter.ToInt16(data, j) / 32768f,
                    24 => (data[j] | data[j+1] << 8 | (sbyte)data[j+2] << 16) / 8388608f,
                    32 when format == 3 => BitConverter.ToSingle(data, j),
                    _ => BitConverter.ToInt32(data, j) / 2147483648f
                };
                samples[i] = float.IsNaN(value) ? 0f : Math.Max(-1f, Math.Min(value, 1f));
            }
            emit(wave, samples);
        }
    }
}
