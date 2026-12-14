using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Services;

/// <summary>
/// 本地密码保管（Linux 版，替代 Windows DPAPI）。
///
/// 用 AES-256-GCM 加密后写进 store.json；密钥单独放在数据目录下的
/// <c>.credential.key</c>（权限 600）。这与「cookies.json 明文落盘」是同级的
/// 本地信任模型：只能挡住随手翻看 store.json 的人，挡不住已经拿到本机
/// 用户目录读取权的攻击者 —— 后者在 Linux 上原本就能读到你的一切。
/// </summary>
public sealed class CredentialStore
{
    private const string PasswordKey = "campusNetPasswordCipher";
    private const string KeyFileName = ".credential.key";

    private readonly AppStore _store;
    private readonly string _keyPath;

    public CredentialStore(AppStore store, StoragePaths paths)
    {
        _store = store;
        _keyPath = Path.Combine(paths.Root, KeyFileName);
    }

    /// <summary>加密保存；空串等于清除。返回是否成功</summary>
    public bool SavePassword(string password)
    {
        if (string.IsNullOrEmpty(password))
        {
            ClearPassword();
            return true;
        }

        try
        {
            var key = GetOrCreateKey();
            var nonce = RandomNumberGenerator.GetBytes(12);
            var plain = Encoding.UTF8.GetBytes(password);
            var cipher = new byte[plain.Length];
            var tag = new byte[16];

            using (var aes = new AesGcm(key, 16))
            {
                aes.Encrypt(nonce, plain, cipher, tag);
            }

            var payload = new byte[nonce.Length + tag.Length + cipher.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
            Buffer.BlockCopy(cipher, 0, payload, nonce.Length + tag.Length, cipher.Length);

            _store.Set(PasswordKey, Convert.ToBase64String(payload));
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[credential] 保存失败：{ex.Message}");
            ClearPassword();
            return false;
        }
    }

    public string? LoadPassword()
    {
        var raw = _store.GetString(PasswordKey);
        if (string.IsNullOrEmpty(raw)) return null;

        try
        {
            var payload = Convert.FromBase64String(raw);
            if (payload.Length < 28) throw new FormatException("密文长度不足");

            var nonce = payload.AsSpan(0, 12);
            var tag = payload.AsSpan(12, 16);
            var cipher = payload.AsSpan(28);
            var plain = new byte[cipher.Length];

            using var aes = new AesGcm(GetOrCreateKey(), 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            // 密钥丢了 / 换了机器解不开，清掉免得每次启动都失败
            ClearPassword();
            return null;
        }
    }

    public void ClearPassword() => _store.Remove(PasswordKey);

    private byte[] GetOrCreateKey()
    {
        if (File.Exists(_keyPath))
        {
            var existing = File.ReadAllBytes(_keyPath);
            if (existing.Length == 32) return existing;
        }

        var key = RandomNumberGenerator.GetBytes(32);
        var directory = Path.GetDirectoryName(_keyPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        File.WriteAllBytes(_keyPath, key);
        try
        {
            File.SetUnixFileMode(_keyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch
        {
            // 某些文件系统（FAT / 网络盘）不支持 chmod，退回默认权限
        }

        return key;
    }
}
