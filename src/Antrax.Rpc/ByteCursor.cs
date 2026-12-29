using System.Buffers.Binary;
using System.Text;

namespace Antrax.Rpc;

internal ref struct ByteWriter
{
    private readonly Span<byte> _buffer;
    private int _offset;

    public ByteWriter(Span<byte> buffer)
    {
        _buffer = buffer;
        _offset = 0;
    }

    public int Length => _offset;

    public void WriteByte(byte value)
    {
        Ensure(1);
        _buffer[_offset++] = value;
    }

    public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

    public void WriteUInt16(ushort value)
    {
        Ensure(2);
        BinaryPrimitives.WriteUInt16LittleEndian(_buffer[_offset..], value);
        _offset += 2;
    }

    public void WriteUInt32(uint value)
    {
        Ensure(4);
        BinaryPrimitives.WriteUInt32LittleEndian(_buffer[_offset..], value);
        _offset += 4;
    }

    public void WriteInt32(int value)
    {
        Ensure(4);
        BinaryPrimitives.WriteInt32LittleEndian(_buffer[_offset..], value);
        _offset += 4;
    }

    public void WriteSingle(float value)
    {
        Ensure(4);
        BinaryPrimitives.WriteSingleLittleEndian(_buffer[_offset..], value);
        _offset += 4;
    }

    public void WriteBytes(ReadOnlySpan<byte> value)
    {
        Ensure(value.Length);
        value.CopyTo(_buffer[_offset..]);
        _offset += value.Length;
    }

    public void WriteString(string value, int maxBytes)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length is < 1 || bytes.Length > maxBytes || bytes.Length > 255)
        {
            throw new InvalidDataException("string length is outside the packet bound");
        }

        WriteByte((byte)bytes.Length);
        WriteBytes(bytes);
    }

    public void WriteOptionalString(string? value, int maxBytes)
    {
        if (string.IsNullOrEmpty(value))
        {
            WriteBool(false);
            return;
        }

        WriteBool(true);
        WriteString(value, maxBytes);
    }

    public void WritePrefix(RpcPacketKind kind)
    {
        WriteBytes(RpcProtocol.Magic);
        WriteUInt16(RpcProtocol.Version);
        WriteByte((byte)kind);
        WriteByte(0);
    }

    private void Ensure(int count)
    {
        if (_offset + count > _buffer.Length)
        {
            throw new InvalidDataException("frame exceeds the packet bound");
        }
    }
}

internal ref struct ByteReader
{
    private readonly ReadOnlySpan<byte> _buffer;
    private int _offset;

    public ByteReader(ReadOnlySpan<byte> buffer)
    {
        _buffer = buffer;
        _offset = 0;
    }

    public int Remaining => _buffer.Length - _offset;

    public byte ReadByte()
    {
        Ensure(1);
        return _buffer[_offset++];
    }

    public bool ReadBool()
    {
        var value = ReadByte();
        return value switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException("bool is malformed"),
        };
    }

    public ushort ReadUInt16()
    {
        Ensure(2);
        var value = BinaryPrimitives.ReadUInt16LittleEndian(_buffer[_offset..]);
        _offset += 2;
        return value;
    }

    public uint ReadUInt32()
    {
        Ensure(4);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(_buffer[_offset..]);
        _offset += 4;
        return value;
    }

    public int ReadInt32()
    {
        Ensure(4);
        var value = BinaryPrimitives.ReadInt32LittleEndian(_buffer[_offset..]);
        _offset += 4;
        return value;
    }

    public float ReadSingle()
    {
        Ensure(4);
        var value = BinaryPrimitives.ReadSingleLittleEndian(_buffer[_offset..]);
        _offset += 4;
        return value;
    }

    public ReadOnlySpan<byte> ReadBytes(int count)
    {
        Ensure(count);
        var slice = _buffer.Slice(_offset, count);
        _offset += count;
        return slice;
    }

    public string ReadString(int maxBytes)
    {
        var length = ReadByte();
        if (length < 1 || length > maxBytes)
        {
            throw new InvalidDataException("string length is outside the packet bound");
        }

        return Encoding.UTF8.GetString(ReadBytes(length));
    }

    public string? ReadOptionalString(int maxBytes)
    {
        return ReadBool() ? ReadString(maxBytes) : null;
    }

    public void ExpectEnd()
    {
        if (Remaining != 0)
        {
            throw new InvalidDataException("frame has trailing bytes");
        }
    }

    private void Ensure(int count)
    {
        if (_offset + count > _buffer.Length)
        {
            throw new InvalidDataException("frame is truncated");
        }
    }
}
