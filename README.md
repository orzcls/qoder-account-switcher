# Qoder Account Switcher

Windows 上的 Qoder Desktop / Qoder CN 本机账号切换工具。非官方项目，与 Qoder 官方无关联。

只切换本地登录身份文件，不复制整套工作环境，不修改机器标识。适用于本人拥有并获授权使用的账号。

## 下载与要求

在本仓库 **Releases** 下载 `QoderSwitch-v1.1.zip`，解压后运行：

| 文件 | 产品 |
| --- | --- |
| `QoderSwitch-CN.exe` | 国内版 Qoder CN |
| `QoderSwitch-Intl.exe` | 国际版 Qoder |

面向 Windows 10/11，需要 .NET Framework 4.x，通常随系统提供。不需要 Node.js 或 Python。可执行文件未做代码签名；请核验发布的 SHA-256，不要关闭系统安全防护。

本机 CN 双账号切换及关闭工具后应用继续运行已验证；国际版由使用者完成验收。测试对象为 Qoder Desktop 0.6.1 系列，不保证未来版本、所有设备或旧 Qoder IDE 兼容。

## 首次使用

1. 在对应 Qoder 产品里正常登录账号 A，等待登录成功。
2. 保存未完成的工作并完全退出 Qoder，包括托盘。
3. 双击对应工具，输入 `s`，将当前登录状态保存为 `A`。
4. 正常启动 Qoder，登录账号 B，再完全退出并保存为 `B`。
5. 双击工具，输入存档序号切换，可选择切换后启动 Qoder。

菜单：数字切换、`s` 保存、`d` 删除存档、`q` 退出。国内版与国际版的存档相互独立。

**换电脑时，只复制工具，不复制账号存档。** 每台电脑、每个 Windows 用户均需正常登录各账号一次并重新保存。登录过期或被服务端撤销时，也需要重新登录并更新存档。

## 命令行

以下以国内版为例，国际版替换 exe 文件名即可：

```bat
QoderSwitch-CN.exe status
QoderSwitch-CN.exe list
QoderSwitch-CN.exe save A
QoderSwitch-CN.exe save A --force
QoderSwitch-CN.exe use B --dry-run
QoderSwitch-CN.exe use B --launch
QoderSwitch-CN.exe remove A
```

- `--force`：允许覆盖存档。
- `use ... --dry-run`：预览切换，不替换身份文件。
- `--launch`：切换后启动应用，优先使用官方 Launcher，通过 Windows Explorer 发起启动以避免控制台附着。
- `--close`：允许关闭运行中的目标产品；命令行模式下请求退出后约 10 秒仍未退出，会强制结束。**可能丢失未保存内容，推荐手动完全退出，不要用于正在执行任务的应用。**
- `remove`：删除工具存档，不删除 Qoder 的项目或会话；命令行不再二次确认。


## 保留范围与限制

- 本地会话、项目、Skills、插件文件、MCP 配置、本地自动化和偏好文件不被本工具替换。
- 插件登录、MCP OAuth、账号级智能体等仍可能要求重新授权。后续可能实现恢复旧账号的服务端任务执行历史，以及新手活动完成状态迁移到其他账号。 
- Qoder 会更新登录文件，工具切走前尝试将最新状态写回存档。当前实现以显示名匹配刷新存档；**不同账号显示名相同可能误匹配，暂不支持这种情况，请先使用不同显示名。**
- 列表的星号表示文件哈希完全一致；令牌刷新后没有星号，不一定表示账号未保存。
- 两个身份文件逐个替换，并非跨文件事务；切换过程中不要断电或同时运行多个切换工具。失败时不要反复覆盖，先重新正常登录。
- 存档名请使用简单字母、数字或中文，例如 `A`、`工作账号`，不要使用点目录、Windows 保留名称或路径。

## 数据与安全

仅替换对应 Roaming 目录中的：

```text
auth.v1.dat
auth-profile-overlays.v1.dat
```

产品目录：

```text
国内版：%APPDATA%\com.qodercn.app.stable
国际版：%APPDATA%\com.qoder.app.stable
```

工具存档位于：

```text
%LOCALAPPDATA%\qoder-switch\profiles\cn
%LOCALAPPDATA%\qoder-switch\profiles\intl
```

每份存档包含两个加密身份文件和 `meta.json`（显示名、哈希、保存时间、可用时的密钥指纹）。未识别的当前身份可能暂存到单个 `_切换前` 槽位，之后可能被覆盖，不是永久备份。

工具保留 Qoder 原有加密格式，不解密登录令牌、不上传存档。加密文件仍属于敏感凭据，不要分享、提交 Git、打包发布或放进公共网盘。加密依赖本机 Windows 用户及应用密钥；密钥指纹检查不是完整的跨设备安全验证，旧存档缺失指纹时尤其不能依赖它。

`status` / `list` 可能记住安装路径或补记旧存档密钥指纹，不是严格零写入命令。工具启动 Qoder 后，Qoder 本身仍会正常联网。

## 从源码编译

在 Windows 上运行：

```bat
build.cmd
```

脚本调用系统 .NET Framework 的 C# 编译器，生成 `dist` 下两个 exe。同一份 `src/QoderSwitch.cs` 通过 `CN` 编译条件区分产品。构建不要求下载依赖。

## 常见问题

**关闭工具会让 Qoder 退出吗？**
本版本优先通过 Explorer 启动官方 Launcher，CN 实测工具窗口退出后应用继续运行。若安装位置无法发现，请手动启动 Qoder。

**为什么少了云端自动化？**
它们属于另一个账号，切回原账号即可查看；本地自动化保留不代表云端任务跨账号共享。

**为什么换电脑不能直接用旧存档？**
登录文件与本机用户及加密密钥相关。在新电脑正常登录并重新保存，而不是搬运凭据或覆盖 Local State。

**如何卸载？**
删除下载的工具即可停止使用。需要移除敏感存档时，另行删除 `%LOCALAPPDATA%\qoder-switch`；这会失去所有已保存的切号身份，但不会删除 Qoder 会话和项目。

## 发布记录

### v1.1

- 提供国内版与国际版独立可执行文件。
- 优先通过官方 Launcher 启动，解决控制台日志附着和窗口关闭影响应用的问题。
- 增加登录状态回写、重复存档提示、运行状态检查及密钥指纹匹配。
- 本地数据原地保留，不做重复整目录备份。

本项目仅发布自行编写的切换器源码及构建产物，不分发 Qoder 应用本体、私有数据或用户凭据。使用前请评估风险并遵守服务条款。
