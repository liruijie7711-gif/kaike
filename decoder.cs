using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

public static class KaiKeDecoder
{
    static readonly byte[] CoreKey = new byte[] { 0x68, 0x7A, 0x48, 0x52, 0x41, 0x6D, 0x73, 0x6F, 0x35, 0x6B, 0x49, 0x6E, 0x62, 0x61, 0x78, 0x57 };
    static readonly byte[] ModifyKey = new byte[] { 0x23, 0x31, 0x34, 0x6C, 0x6A, 0x6B, 0x5F, 0x21, 0x5C, 0x5D, 0x26, 0x30, 0x55, 0x3C, 0x27, 0x28 };

    static readonly int[][] BrTable = new int[][] {
        new int[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 },
        new int[] { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 }
    };
    static readonly int[][] SrTable = new int[][] {
        new int[] { 44100, 48000, 32000 },
        new int[] { 22050, 24000, 16000 },
        new int[] { 11025, 12000, 8000 }
    };

    // ---------- 基础工具 ----------

    static byte[] AesEcbDecrypt(byte[] key, byte[] data, int len)
    {
        int blockLen = len / 16 * 16;
        byte[] raw = new byte[blockLen];
        using (Aes aes = Aes.Create())
        {
            aes.Mode = CipherMode.ECB;
            aes.Padding = PaddingMode.None;
            aes.Key = key;
            using (ICryptoTransform dec = aes.CreateDecryptor())
            {
                dec.TransformBlock(data, 0, blockLen, raw, 0);
            }
        }
        int pad = raw[blockLen - 1];
        if (pad <= 0 || pad > 16) pad = 0;
        byte[] res = new byte[blockLen - pad];
        Buffer.BlockCopy(raw, 0, res, 0, res.Length);
        return res;
    }

    static byte[] ReadLenData(byte[] b, ref int pos)
    {
        if (pos + 4 > b.Length) return new byte[0];
        uint n = BitConverter.ToUInt32(b, pos);
        pos += 4;
        if (n == 0 || n > (uint)(b.Length - pos)) return new byte[0];
        byte[] d = new byte[n];
        Buffer.BlockCopy(b, pos, d, 0, (int)n);
        pos += (int)n;
        return d;
    }

    static byte[] BuildKeyBox(byte[] key)
    {
        byte[] box = new byte[256];
        for (int i = 0; i < 256; i++) box[i] = (byte)i;
        int keyLen = key.Length;
        int keyOffset = 0;
        byte lastByte = 0;
        for (int i = 0; i < 256; i++)
        {
            byte c = (byte)((box[i] + lastByte + key[keyOffset]) & 0xff);
            keyOffset++;
            if (keyOffset >= keyLen) keyOffset = 0;
            byte t = box[i];
            box[i] = box[c];
            box[c] = t;
            lastByte = c;
        }
        return box;
    }

    static byte Ks(byte[] box, int i)
    {
        int j = (i + 1) & 0xff;
        return box[(box[j] + box[(box[j] + j) & 0xff]) & 0xff];
    }

    // ---------- 音频起点识别 ----------

    static int FrameLen(byte[] h)
    {
        if (h[0] != 0xFF || (h[1] & 0xE0) != 0xE0) return 0;
        int verBits = (h[1] >> 3) & 0x03;
        int layer = (h[1] >> 1) & 0x03;
        if (verBits == 1 || layer != 1) return 0;
        int brIdx = (h[2] >> 4) & 0x0F;
        int srIdx = (h[2] >> 2) & 0x03;
        int pad = (h[2] >> 1) & 0x01;
        if (brIdx == 0 || brIdx == 15 || srIdx == 3) return 0;
        int tbl = (verBits == 3) ? 0 : 1;
        int srTbl = (verBits == 3) ? 0 : ((verBits == 2) ? 1 : 2);
        int br = BrTable[tbl][brIdx];
        int sr = SrTable[srTbl][srIdx];
        if (br == 0 || sr == 0) return 0;
        if (verBits == 3) return (144 * br * 1000 / sr) + pad;
        return (72 * br * 1000 / sr) + pad;
    }

    static bool IsAudioStart(byte[] b, byte[] box, int pos)
    {
        if (pos + 16 > b.Length) return false;
        byte[] h = new byte[8];
        for (int i = 0; i < 8; i++) h[i] = (byte)(b[pos + i] ^ Ks(box, i));

        if (h[0] == 0x49 && h[1] == 0x44 && h[2] == 0x33) return (h[3] >= 2 && h[3] <= 4);
        if (h[0] == 0x66 && h[1] == 0x4C && h[2] == 0x61 && h[3] == 0x43) return true;

        int len1 = FrameLen(h);
        if (len1 <= 0) return false;
        int p2 = pos + len1;
        if (p2 + 4 > b.Length) return false;
        byte[] h2 = new byte[4];
        for (int i = 0; i < 4; i++) h2[i] = (byte)(b[p2 + i] ^ Ks(box, (len1 + i) & 0xff));
        int len2 = FrameLen(h2);
        if (len2 <= 0) return false;
        int p3 = p2 + len2;
        if (p3 + 4 > b.Length) return false;
        byte[] h3 = new byte[4];
        for (int i = 0; i < 4; i++) h3[i] = (byte)(b[p3 + i] ^ Ks(box, ((len1 + len2 + i) & 0xff)));
        return FrameLen(h3) > 0;
    }

    // ---------- 元数据 ----------

    static string Field(string json, string name)
    {
        Match m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    static string ArtistField(string json)
    {
        Match m = Regex.Match(json, "\"artist\"\\s*:\\s*\\[\\s*\\[\\s*\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    // ---------- ID3v2.3 标签 ----------

    static byte[] Syncsafe(int size)
    {
        return new byte[] {
            (byte)((size >> 21) & 0x7f), (byte)((size >> 14) & 0x7f),
            (byte)((size >> 7) & 0x7f),  (byte)(size & 0x7f)
        };
    }

    static byte[] TextFrame(string id, string text)
    {
        if (string.IsNullOrEmpty(text)) return new byte[0];
        byte[] enc = Encoding.Unicode.GetBytes(text);      // UTF-16LE
        int contentLen = 1 + 2 + enc.Length;                // 编码字节 + BOM + 正文
        byte[] frame = new byte[10 + contentLen];
        byte[] idb = Encoding.ASCII.GetBytes(id);
        Buffer.BlockCopy(idb, 0, frame, 0, 4);
        byte[] size = new byte[] { (byte)(contentLen >> 24), (byte)(contentLen >> 16), (byte)(contentLen >> 8), (byte)contentLen };
        Buffer.BlockCopy(size, 0, frame, 4, 4);
        frame[10] = 0x01;                                   // UTF-16 with BOM
        frame[11] = 0xFF; frame[12] = 0xFE;                 // BOM
        Buffer.BlockCopy(enc, 0, frame, 13, enc.Length);
        return frame;
    }

    static byte[] ApicFrame(byte[] img)
    {
        if (img == null || img.Length < 100) return new byte[0];
        string mime = "image/jpeg";
        if (img.Length > 8 && img[0] == 0x89 && img[1] == 0x50) mime = "image/png";
        byte[] mimeB = Encoding.ASCII.GetBytes(mime);
        byte[] desc = Encoding.Unicode.GetBytes("");         // 编码 0x01，BOM + 空描述
        int contentLen = 1 + mimeB.Length + 1 + 1 + 2 + img.Length;
        byte[] frame = new byte[10 + contentLen];
        Buffer.BlockCopy(Encoding.ASCII.GetBytes("APIC"), 0, frame, 0, 4);
        byte[] size = new byte[] { (byte)(contentLen >> 24), (byte)(contentLen >> 16), (byte)(contentLen >> 8), (byte)contentLen };
        Buffer.BlockCopy(size, 0, frame, 4, 4);
        int p = 10;
        frame[p++] = 0x01;                                  // 描述用 UTF-16
        Buffer.BlockCopy(mimeB, 0, frame, p, mimeB.Length); p += mimeB.Length;
        frame[p++] = 0x00;                                   // MIME 结束
        frame[p++] = 0x03;                                   // 封面（正面前）
        frame[p++] = 0xFF; frame[p++] = 0xFE;                // 空描述的 BOM
        Buffer.BlockCopy(img, 0, frame, p, img.Length);
        return frame;
    }

    static byte[] BuildId3(string title, string artist, string album, byte[] cover)
    {
        byte[] f1 = TextFrame("TIT2", title);
        byte[] f2 = TextFrame("TPE1", artist);
        byte[] f3 = TextFrame("TALB", album);
        byte[] f4 = ApicFrame(cover);
        int total = f1.Length + f2.Length + f3.Length + f4.Length;
        byte[] tag = new byte[10 + total];
        tag[0] = 0x49; tag[1] = 0x44; tag[2] = 0x33;        // ID3
        tag[3] = 0x03; tag[4] = 0x00;                       // v2.3
        tag[5] = 0x00;                                      // flags
        byte[] sz = Syncsafe(total);
        Buffer.BlockCopy(sz, 0, tag, 6, 4);
        int p = 10;
        foreach (byte[] f in new byte[][] { f1, f2, f3, f4 })
        {
            if (f.Length == 0) continue;
            Buffer.BlockCopy(f, 0, tag, p, f.Length);
            p += f.Length;
        }
        return tag;
    }

    static int ExistingId3Size(byte[] audio)
    {
        if (audio.Length < 10) return 0;
        if (!(audio[0] == 0x49 && audio[1] == 0x44 && audio[2] == 0x33)) return 0;
        int size = ((audio[6] & 0x7f) << 21) | ((audio[7] & 0x7f) << 14) | ((audio[8] & 0x7f) << 7) | (audio[9] & 0x7f);
        int total = 10 + size;
        if ((audio[5] & 0x10) != 0) total += 10;
        return total;
    }

    // ---------- 主流程 ----------

    public static string Decode(string ncmPath, string outDirectory, out string format, out string title, out string artist)
    {
        byte[] b = File.ReadAllBytes(ncmPath);
        if (b.Length < 20 || Encoding.ASCII.GetString(b, 0, 8) != "CTENFDAM")
            throw new Exception("不是有效的 ncm 文件");

        int pos = 10;
        byte[] keyData = ReadLenData(b, ref pos);
        for (int i = 0; i < keyData.Length; i++) keyData[i] ^= 0x64;
        byte[] keyArea = AesEcbDecrypt(CoreKey, keyData, keyData.Length);
        if (keyArea.Length <= 17) throw new Exception("密钥盒解析失败");
        byte[] key = new byte[keyArea.Length - 17];
        Buffer.BlockCopy(keyArea, 17, key, 0, key.Length);

        byte[] modify = ReadLenData(b, ref pos);
        format = "mp3";
        title = null;
        artist = null;
        string album = null;
        if (modify.Length > 22)
        {
            for (int i = 0; i < modify.Length; i++) modify[i] ^= 0x63;
            try
            {
                string b64 = Encoding.ASCII.GetString(modify, 22, modify.Length - 22);
                byte[] cipher = Convert.FromBase64String(b64);
                byte[] metaBytes = AesEcbDecrypt(ModifyKey, cipher, cipher.Length);
                string json = Encoding.UTF8.GetString(metaBytes, 6, metaBytes.Length - 6).TrimEnd('\0');
                string f = Field(json, "format");
                if (!string.IsNullOrEmpty(f)) format = f;
                title = Field(json, "musicName");
                artist = ArtistField(json);
                album = Field(json, "album");
            }
            catch { }
        }

        pos += 9;                        // crc32 + 间隔
        byte[] cover = ReadLenData(b, ref pos);   // 封面图

        byte[] box = BuildKeyBox(key);
        int audioStart = -1;
        int scanTo = Math.Min(b.Length - 16, pos + 2 * 1024 * 1024);
        for (int p = pos; p < scanTo; p++)
        {
            if (IsAudioStart(b, box, p)) { audioStart = p; break; }
        }
        if (audioStart < 0) throw new Exception("找不到音频段");

        int audioLen = b.Length - audioStart;
        byte[] audio = new byte[audioLen];
        Buffer.BlockCopy(b, audioStart, audio, 0, audioLen);
        int chunk = 0x8000;
        for (int off = 0; off < audioLen; off += chunk)
        {
            int n = Math.Min(chunk, audioLen - off);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) & 0xff;
                audio[off + i] ^= box[(box[j] + box[(box[j] + j) & 0xff]) & 0xff];
            }
        }

        // mp3 写入带封面的 ID3v2.3；flac 原样输出（它自带 Vorbis 注释与图片块）
        byte[] output;
        if (format == "mp3")
        {
            int skip = ExistingId3Size(audio);
            byte[] tag = BuildId3(title, artist, album, cover);
            output = new byte[tag.Length + audio.Length - skip];
            Buffer.BlockCopy(tag, 0, output, 0, tag.Length);
            Buffer.BlockCopy(audio, skip, output, tag.Length, audio.Length - skip);
        }
        else
        {
            output = audio;
        }

        string baseName = Path.GetFileNameWithoutExtension(ncmPath);
        string outPath = Path.Combine(outDirectory, baseName + "." + format);
        int k = 2;
        while (File.Exists(outPath))
        {
            outPath = Path.Combine(outDirectory, baseName + " (" + k + ")." + format);
            k++;
        }
        File.WriteAllBytes(outPath, output);
        return outPath;
    }
}
