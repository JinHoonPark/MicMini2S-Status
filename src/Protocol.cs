namespace MicMiniStatus;

/// <param name="Unit">송신기 번호(1 또는 2)</param>
/// <param name="Gauge">배터리 단계. 1이 가득, 7이 방전 직전이다.</param>
record Transmitter(int Unit, int Gauge, bool Charging, bool NoiseCancelling, bool LowCut)
{
    /// <summary>수신기는 7단계만 알려 주므로 퍼센트는 추정치다.</summary>
    public int Percent => Gauge switch { <= 1 => 100, 2 => 85, 3 => 70, 4 => 55, 5 => 40, 6 => 20, _ => 5 };
}

/// <summary>
/// 수신기가 스스로 보내는 DUML 프레임을 해석한다.
/// 형식 출처: ShadowBitBasher/DJI-Mic-Control의 PROTOCOL.md (Unlicense), usokawa/dji-mic-mo.
/// </summary>
static class Protocol
{
    const int StatusHeader = 52, SlotSize = 32, CrcSize = 2;

    /// <summary>버퍼 앞쪽에서 온전한 프레임을 꺼낸다. 꺼낸 부분과 해석할 수 없는 바이트는 버퍼에서 지운다.</summary>
    public static byte[]? TakeFrame(List<byte> buffer)
    {
        while (buffer.Count >= 4)
        {
            int length = buffer[1] | (buffer[2] & 0x03) << 8;
            if (buffer[0] != 0x55 || length < 13 || Crc8(buffer) != buffer[3])
            {
                buffer.RemoveAt(0);
                continue;
            }
            if (buffer.Count < length) return null;
            byte[] frame = buffer.GetRange(0, length).ToArray();
            if (Crc16(frame) != 0)
            {
                buffer.RemoveAt(0);
                continue;
            }
            buffer.RemoveRange(0, length);
            return frame;
        }
        return null;
    }

    /// <returns>연결된 송신기 목록. 상태 프레임이 아니면 null.</returns>
    public static List<Transmitter>? ParseStatus(byte[] frame)
    {
        if (frame.Length < StatusHeader + CrcSize || frame[9] != 0x5B || frame[10] != 0x03 || frame[14] != 0x03) return null;
        var result = new List<Transmitter>();
        for (int slot = StatusHeader; slot + SlotSize + CrcSize <= frame.Length; slot += SlotSize)
        {
            if (frame[slot] != 0x02 || frame[slot + 1] is not (1 or 2)) continue;
            byte flags = frame[slot + 7];
            result.Add(new Transmitter(frame[slot + 1], flags >> 2 & 7, (flags & 0x02) != 0, (flags & 0x01) != 0, (frame[slot + 9] & 0x20) != 0));
        }
        return result;
    }

    static byte Crc8(List<byte> header)
    {
        int crc = 0x77;
        for (int i = 0; i < 3; i++)
        {
            crc ^= header[i];
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0x8C : crc >> 1;
        }
        return (byte)crc;
    }

    /// <returns>CRC까지 포함한 프레임 전체가 정상이면 0.</returns>
    static int Crc16(byte[] frame)
    {
        int crc = 0x3692;
        foreach (byte value in frame)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0x8408 : crc >> 1;
        }
        return crc;
    }
}
