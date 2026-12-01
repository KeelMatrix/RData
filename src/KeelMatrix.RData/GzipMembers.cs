using ICSharpCode.SharpZipLib.Checksum;
using ICSharpCode.SharpZipLib.Zip.Compression;
using ICSharpCode.SharpZipLib.Zip.Compression.Streams;

namespace KeelMatrix.RData;

// SharpZipLib 1.4.2 supplies the buffered raw inflater. Read the RFC 1952 framing here
// so FHCRC is checked in little-endian order, including on continuation members.
internal sealed class GzipMembers(Stream source) : InflaterInputStream(source, new Inflater(true))
{
    private readonly Crc32 checksum = new();
    private bool inMember, completed, finished;

    private int HeaderByte()
    {
        int value = inputBuffer.ReadLeByte();
        checksum.Update(value);
        return value;
    }

    private bool StartMember()
    {
        if (inputBuffer.Available == 0) inputBuffer.Fill();
        if (inputBuffer.Available == 0) return false;
        checksum.Reset();
        if (HeaderByte() != 0x1f || HeaderByte() != 0x8b || HeaderByte() != 8)
        {
            if (completed) return false;
            throw new RDataException(RDataError.InvalidFormat);
        }
        int flags = HeaderByte();
        if ((flags & 0xe0) != 0)
        {
            if (completed) return false;
            throw new RDataException(RDataError.InvalidFormat);
        }
        for (int i = 0; i < 6; i++) HeaderByte();
        if ((flags & 4) != 0)
        {
            int length = HeaderByte() | (HeaderByte() << 8);
            for (int i = 0; i < length; i++) HeaderByte();
        }
        if ((flags & 8) != 0) SkipText();
        if ((flags & 16) != 0) SkipText();
        if ((flags & 2) != 0 && inputBuffer.ReadLeShort() != (checksum.Value & 0xffff))
            throw new RDataException(RDataError.InvalidFormat);
        checksum.Reset();
        return true;
    }

    private void SkipText()
    {
        while (HeaderByte() != 0) { }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        while (!finished && count > 0)
        {
            if (!inMember && !StartMember())
            {
                finished = true;
                break;
            }
            inMember = true;
            int read = base.Read(buffer, offset, count);
            checksum.Update(new ArraySegment<byte>(buffer, offset, read));
            if (inf.IsFinished)
            {
                inputBuffer.Available += inf.RemainingInput;
                if ((uint)inputBuffer.ReadLeInt() != (uint)checksum.Value || (uint)inputBuffer.ReadLeInt() != (uint)inf.TotalOut)
                    throw new RDataException(RDataError.InvalidFormat);
                inf.Reset();
                inMember = false;
                completed = true;
            }
            if (read > 0) return read;
        }
        return 0;
    }
}
