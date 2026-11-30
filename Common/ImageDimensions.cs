namespace Keepsake.Common;

/// <summary>Reads pixel dimensions from JPEG, PNG, and WebP headers without native GDI dependencies.</summary>
public static class ImageDimensions
{
    public static (int Width, int Height) Read(byte[] bytes)
    {
        if (bytes.Length >= 24 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            var w = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            var h = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            if (w > 0 && h > 0) return (w, h);
        }

        if (bytes.Length >= 10 && bytes[0] == 0xFF && bytes[1] == 0xD8)
        {
            var i = 2;
            while (i + 9 < bytes.Length)
            {
                if (bytes[i] != 0xFF) { i++; continue; }
                var marker = bytes[i + 1];
                if (marker == 0xD9 || marker == 0xDA) break;
                if (marker == 0x00 || (marker >= 0xD0 && marker <= 0xD7)) { i += 2; continue; }

                var segLen = (bytes[i + 2] << 8) | bytes[i + 3];
                if (segLen < 2) break;

                if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF)
                {
                    var h = (bytes[i + 5] << 8) | bytes[i + 6];
                    var w = (bytes[i + 7] << 8) | bytes[i + 8];
                    if (w > 0 && h > 0) return (w, h);
                }

                i += 2 + segLen;
            }
        }

        if (bytes.Length >= 30 && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
            && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P')
        {
            if (bytes[12] == 'V' && bytes[13] == 'P' && bytes[14] == '8' && bytes[15] == 'X')
            {
                var w = 1 + (bytes[24] | (bytes[25] << 8) | (bytes[26] << 16));
                var h = 1 + (bytes[27] | (bytes[28] << 8) | (bytes[29] << 16));
                if (w > 0 && h > 0) return (w, h);
            }
            if (bytes[12] == 'V' && bytes[13] == 'P' && bytes[14] == '8' && bytes[15] == ' ' && bytes.Length >= 30)
            {
                var w = (bytes[26] | (bytes[27] << 8)) & 0x3FFF;
                var h = (bytes[28] | (bytes[29] << 8)) & 0x3FFF;
                if (w > 0 && h > 0) return (w, h);
            }
        }

        return (800, 600);
    }
}
