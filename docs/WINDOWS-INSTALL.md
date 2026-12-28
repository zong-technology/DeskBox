# DeskBox Windows 安装与便携版

## 系统要求

- Windows 10 或 Windows 11，64 位。
- Microsoft .NET Framework 4.8 或更高版本。
- 测试包为未签名候选版本，Windows 可能提示发布者无法验证。

下载后先核对配套的 SHA-256 清单。便携包内的 `BUILD-MANIFEST.json` 记录版本、构建者提供的源码提交和程序哈希。若 `NativeAndInstallerVerified=false`，该包尚未通过完整 Windows 验收。安装冒烟的单独回执为 `smoke.json`，完整验收的安装报告另行提供。

## 安装或升级

1. 通过系统托盘退出正在运行的 DeskBox。安装器检测到应用运行时会阻止替换。
2. 运行 `DeskBox-<版本>-Setup.exe` 或 CI 候选包中的 `DeskBox-Setup.exe`。首次安装默认使用当前 Windows 用户的 `%LOCALAPPDATA%\Programs\DeskBox`。已有 `D:\DeskBox\DeskBox.exe` 时优先使用该目录。已由此安装器登记的安装会沿用原目录。
3. 安装器在替换不同版本前备份旧程序。相同程序哈希的重复安装保留已有回退副本。
4. 从开始菜单启动 DeskBox。卸载和程序回退不会删除用户数据。

## 便携版

解压 `DeskBox-<版本>-Portable.zip`，进入 `DeskBox` 文件夹并运行 `DeskBox.exe`。安装器不是运行便携版的前置条件。数据目录按以下顺序解析：

1. 环境变量 `DESKBOX_HOME`。
2. `D:\DeskBox\data`。
3. 当前用户的 `%LOCALAPPDATA%\DeskBox\data`。
4. 如果以上目录均不可写，使用程序目录旁的 `data` 作为最后回退位置。

便携版与安装版使用相同的数据目录规则。只在可信的 Windows 用户账户和本地工程目录中保存敏感工程资料。

## 可选文档解析依赖

普通桌面、文件管理及工程服务不依赖 Python。PDF 解析需要本机 Python 3.12+ 和 PyMuPDF；XLSX/XLSM 需要 openpyxl。DOCX、CSV 与文本解析使用随 Python 提供的 ZIP/XML/CSV 能力。可在安装目录运行 `tools\install-document-skills.ps1` 安装及检查依赖，或通过 `DESKBOX_DOCUMENT_PYTHON` 指定 Python 完整路径。没有依赖时界面会报告解析器不可用；不会将其显示为已解析。

## 回退和卸载

- 回退前先退出 DeskBox，再从开始菜单选择“回退到升级前版本”，或运行安装目录的 `rollback.cmd`。回退只更换程序，不回退项目和用户数据。
- 从 Windows“已安装的应用”卸载。卸载不会删除用户数据目录。
- 覆盖升级前备份重要资料，并检查安装目录及回退副本所在磁盘的可用空间。

## 验收边界

安装报告列明对应 Windows 运行的自动验收范围。自动化测试使用合成数据；安装验收不代表持证 TIA Portal V20 实机、DeltaV 生产环境、商业模型语音或任何生产控制操作已验收。生产 PLC/DCS 功能仍按离线资料分析及授权只读边界使用。

### 便携候选的校验记录

R1.5 起，完整验收的 Windows 下载归档提供 `PORTABLE-LAUNCH.json`。其中 `ArchiveSHA256` 对应内层便携 ZIP，`PayloadSHA256` 对应解压后的程序。验收使用独立数据目录，检查两次启动、主窗口中的桌面入口、正常退出以及已有文件的保存情况。可选依赖检查脚本位于解压目录的 `tools` 中。
