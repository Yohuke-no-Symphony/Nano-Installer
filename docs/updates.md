# Update integration contract v1 / 更新对接协议

This document defines the producer and consumer boundary. The release selector, homepage feed, client download UI and macOS replacement helper are separate components.

## Producing a release

Use a complete release tag, never just a display version. AegiNext passes `rel/beta/1.0.0.5`, `1.0.0-beta.5` and a separate numeric file version such as `1.0.0.1234`. The ID is `AegiNext`. RID values for this product are `win-x64`, `osx-arm64` and `osx-x64`.

1. On Windows, optionally configure `NANO_SIGN_THUMBPRINT` with the certificate's 40-digit hexadecimal thumbprint and `NANO_TIMESTAMP_URL` with the RFC 3161 server. Set `NANO_SIGNTOOL_PATH` to an absolute Windows SDK SignTool path on the trusted packaging machine. The builder writes product resources and signs the uninstaller and wizard before compression. SignTool uses SHA-256, timestamps and verifies each signature. An incomplete pair fails the build. Timestamping requires connectivity to the configured service.
2. Build the final EXE. When Authenticode is enabled the completed EXE is also signed and verified. For macOS, finish DMG creation, distribution signing and any stapling first.
3. Set `NANO_SIGN_KEY` to the **path** of a protected P-256 private key PEM outside every input/output tree. Provide it only to trusted build processes. A project's `Signing.KeyEnvironment` can select an alternative required variable. No key material belongs in the project or package. Signing is optional unless requested. Treat a missing requested signature as a failed release.
4. Sign the finished file. Windows `build` does this automatically when a key is configured. For other artifacts use `sign` below. Never re-sign the EXE, rename the artifact or modify a DMG after this step.
5. Keep `<artifact>.sig.json` beside each artifact. Include both files in the release inventory. Publish the release manifest only after the referenced files are available and verified.

```powershell
nano-installer sign AegiNext-1.0.0-beta.5-osx-arm64.dmg --product AegiNext --tag rel/beta/1.0.0.5 --rid osx-arm64
nano-installer verify AegiNext-1.0.0-beta.5-osx-arm64.dmg --public-key publisher.pub --product AegiNext --tag rel/beta/1.0.0.5 --rid osx-arm64
```

## ES256 sidecar

The [test artifact](../Tests/Vectors/release.dat), [JSON](../Tests/Vectors/release.dat.sig.json) and [public key](../Tests/Vectors/verify.pub) form a positive test vector. Only the public key is distributed. Never trust the test key in production.

| JSON field | Representation |
|---|---|
| schemaVersion, algorithm | Integer 1 and literal string ES256 |
| productId, tag, rid | Exact case-sensitive strings from the release identity |
| fileName | Final basename, including extension |
| size | Nonnegative integer byte count |
| sha256 | 64 lowercase hex characters, SHA-256 of the entire final artifact |
| signature | Standard padded Base64 of 64 bytes, IEEE P1363 big-endian r and s, each 32 bytes |

Input to ECDSA P-256 with SHA-256 is UTF-8 without BOM. Concatenate the following lines with a single LF after each line, including the last one. Use the actual field values, decimal invariant size, no surrounding whitespace or JSON quoting. Empty or whitespace-only fields and control characters are rejected. The JSON representation, property order and escaping are outside the signature.

```text
NanoInstaller/1
ES256
NanoFixture
rel/beta/1.2.3.4
win-x64
release.dat
18
592922b1c373a7c746274ac7187ec63703170eb8cd82720e947470d17eed720f
```

```powershell
nano-installer verify Tests/Vectors/release.dat --public-key Tests/Vectors/verify.pub --product NanoFixture --tag rel/beta/1.2.3.4 --rid win-x64
```

The .NET entry points are `ArtifactSigner.Read`, `LoadKey` and `Verify` in [Signing](../src/NanoInstaller.Signing/ArtifactSigner.cs). Reject unknown or malformed metadata, parsing errors and failed verification. The CLI with `--public-key` checks the expected identity too. Bare `verify setup.exe` checks the internal inventory and hashes only. It cannot authenticate the publisher. Use a trusted key pinned independently of the downloaded feed and refuse replay or downgrade by comparing the signed release with local state.

## 客户端对接

1. 官网静态清单提供候选版本、完整标签、平台、下载地址、签名地址及大小。客户端按产品、渠道、RID 和版本选择，默认询问下载。可配置自动下载，安装前仍需确认。
2. 下载到受保护的临时目录。限制清单和签名大小，签名文件最多 16 KiB。下载结束后使用最终文件名，校验发布身份、字节数、SHA-256、ES256 和产品要求的系统签名。不要从同一次下载取得信任公钥。签名不匹配、旧版本、未经允许的渠道或架构均终止更新。
3. Windows 客户端先处理未保存的工程。每次生成 32 位无连字符 GUID，创建未置位的本地事件 `Local\NanoInstaller.Ready.<guid:N>`，用下列参数启动已验证的安装包。调用端同时等待事件和安装器进程退出，设置合理超时。收到事件后再正常退出并关闭后台进程，失败或超时保留当前应用。
4. 安装器核验进程映像与注册目录，持有进程句柄，发出事件后最多等待 120 秒。升级沿用原范围和目录，不能指定外部重启程序。成功后由原用户进程启动计划指定的入口。退出码和迁移限制见 [Windows 生命周期](windows.md)。
5. macOS 下载同样的独立签名与原 DMG。验签后的替换、恢复、重启交给独立原生助手。这里没有修改官网、客户端或 Mac 助手。

```bat
AegiNext-1.0.0-beta.5-win-x64-setup.exe --upgrade --wait-pid 1234 --ready-event 1bfb42eb091d48e19efb11cf5557bc0d --relaunch
```
