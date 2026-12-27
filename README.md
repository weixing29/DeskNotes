# DeskNotes

**轻量、免费、开源的 Windows 桌面便笺与分类笔记库。**

[产品官网](https://www.roxilingt.com/desknotes/) · [下载安装](https://github.com/weixing29/DeskNotes/releases/latest) · [自建同步服务](backend/BACKEND_README.md) · [版本记录](CHANGELOG.md)

![License MIT](https://img.shields.io/badge/license-MIT-yellow) ![Platform Windows](https://img.shields.io/badge/platform-Windows-blue) ![Version](https://img.shields.io/github/v/release/weixing29/DeskNotes)

DeskNotes 是 Ffreeword 维护的 MIT 开源项目。便笺、分类库与本地备份无需账户或联网；跨设备同步可注册官方云账户，也可自行部署同仓库的服务端。

## 实际客户端界面

![DeskNotes 鼠尾草绿界面（合成示例笔记）](website/assets/ui-sage.png)

[都市玫瑰预览](website/assets/ui-rose.png) · [星夜深色预览](website/assets/ui-dark.png) · [官网主题展示](https://www.roxilingt.com/desknotes/#appearance)

## 功能
- 六套现代主题：鼠尾草绿、奶油琥珀、都市玫瑰、暮色香芋、雾霭晴蓝、星夜深色。圆角卡片、分类侧栏、清爽搜索、便笺与阅读预览，按独立资料库保存主题。
- 桌面便笺：自动保存、置顶、颜色和字号、拖动调整大小、富文本与图片粘贴。
- 笔记库：按主题/来源分类，全文搜索，手动分类锁定；私密内容的列表预览默认隐藏。
- 安静的桌面：关闭按钮和最小化均缩至托盘，只有主动删除命令才删除；托盘双击只打开笔记库，支持隐藏全部。
- 数据迁移：可选来源桥接脚本从当前 Windows Sticky Notes 和 Obsidian Markdown 读取并保留原始资料；支持来源更新防冲突，本地备份恢复。
- 云同步（可选）：注册官方云账户或自行部署 Flask/SQLAlchemy 后端，同一账户的授权设备仅同步本账户数据，离线重试及删除记录。
- 独立资料库：同一 Windows 电脑上可选择各自的资料库；首次绑定云账号时明确确认上传本地笔记，切换不会复制其他资料。
- 设备与版本管理：独立设备 ID、设备名称、账号、在线状态和版本；管理员可以发布更新包、推送提醒、查看回执。
- 安全更新：客户端点击确认后通过 HTTPS 获取升级包，校验 SHA-256 和程序集版本，保存并备份，原子替换和失败回滚。

**免费本地功能，云同步可选。** 官网云服务开放自助注册，所有账户的数据互相隔离；公共服务初始额度为每个新注册账户 20 MiB、1000 篇有效笔记、20 台设备，另有账户数量及注册频率保护（服务额度以官网实时公示为准），可自行部署以获得完全的服务器控制权。普通账号彼此无权读取或修改对方数据；后台对公共账号只呈现管理所需元数据，不呈现笔记正文。可选云同步在服务端存储正文，并不是端到端加密，服务器运营者仍能管理服务器数据库。请勿把密码、密钥等机密信息当普通便笺储存。

## 下载与使用
1. 下载最新 Windows DeskNotes-Setup 安装程序，安装或升级；或下载 ZIP 解压运行 DeskNotes.exe。
2. 本地保存不需要登录。右键托盘进入「笔记库」「设备信息」「云服务器设置」「新建 / 切换独立资料库」。同一 Windows 登录账户内的应用资料库用于防误同步，不取代 Windows 用户或磁盘安全隔离。
3. 旧版升级前从托盘菜单选择「退出」，不要逐张点击删除；安装器保留用户数据和旧版本备份。
4. 如需多设备同步，在客户端直接注册/登录官方云账户；也可以部署自己的服务端，在客户端设置 HTTPS 地址并登录自建账号。

支持 Windows 10/11 及 .NET Framework 4.x。安装包为个人开源项目构建，尚无商业代码签名证书；建议从官方域名或 GitHub Release 下载，核对公布的 SHA-256，避免非官方渠道。

## 构建
Windows PowerShell:

    cd client
    powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
    # 无交互构建及自动化回归（CI）
    powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Headless

构建结果在 client/dist/DeskNotes.exe。可选来源桥接见 [导入与迁移说明](docs/IMPORT.md)。

服务端详见 [自建服务端指南](backend/BACKEND_README.md)。例如从 backend/ 安装 requirements、创建自己的账户和运行本地开发服务器；需要公开部署时使用 HTTPS、独立数据库、强密钥与私有备份，按实际需求启用注册及额度限制。不要把生产数据库、环境变量或个人便笺加入仓库。

## 项目结构
- client/：Windows C# / WinForms 客户端、构建、安装器、可选来源桥接。
- backend/：Python Flask 同步 API、管理员后台、设备/更新服务、数据库迁移、自动测试及部署示例。
- website/：官方产品网站的静态 HTML/CSS/JS 源码。打赏/联系二维码仅在作者明确提供的官网上展示，未复制到 Git 历史。
- docs/：发布流程、操作说明、安全与版本历史。

历史源码来自开发期间保存的版本快照，经隐私清理后导入 Git；历史标签不是伪造的原始 commit。完整开源正式版从 v1.4.2 开始，版本号与 Releases 一一对应。旧源码不代表当前安全建议，建议使用最新稳定版。

## 贡献与反馈
欢迎 Issues 和 Pull Requests。BUG 报告请附版本号、Windows 版本和可复现步骤；不要上传真实便笺、账号、密码、设备凭据或服务器信息。联系作者和自愿打赏请访问[官网](https://www.roxilingt.com/desknotes/)。

许可证：[MIT](LICENSE) · Copyright (c) 2026 Ffreeword.
