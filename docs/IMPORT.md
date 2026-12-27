# 数据导入说明

默认 DeskNotes 仅在本地创建和管理便笺，不会自行扫描其他软件的文件或向第三方上传。

如明确希望将 Windows Sticky Notes 和当前 Obsidian vault 的 Markdown 导入，安装 Python 3.10+，先备份原始资料。可选工具 client/source_bridge.py 读取当前 Windows 账户下的 Sticky Notes SQLite 和 Obsidian 本地 vault 配置，不修改来源内容，也不会导入标记删除的便笺。当前支持纯文本和 Markdown，附件二进制需单独保留。

1. 先在客户端选择正确的独立资料库。将 source_bridge.py 放在 DeskNotes.exe 同目录；若要定期检查来源，设置 DESKNOTES_PYTHONW 为可信本机 pythonw.exe 的完整路径。
2. 运行一次 python source_bridge.py（已有 DeskNotes 数据时）；会生成当前用户默认私有数据目录的导入收件箱。对于非默认独立资料库，请先明确选择该资料库的目录并设置 DESKNOTES_DATA_DIR，然后执行脚本。只有该资料库存在导入收件箱或明确启用标记时，才会自动读取来源；新建资料库不会自动继承旧资料。
3. 如果是新安装且尚未创建 notes.json，可使用 python source_bridge.py --initial，生成原始 Sticky Notes 和 Markdown 本地备份。若现有 notes.json 存在，工具拒绝覆盖；改用普通增量模式。
4. 只有主动登录自己有权限的云服务器后，客户端才同步本地内容。
5. 来源更新按稳定 ID 与原始哈希匹配；来源内容和本地修改冲突时保留两份，避免覆盖用户编辑。删除来源文件不会强制删除 DeskNotes 笔记。

不要把真实的 notes.json、导入收件箱、来源备份或云会话文件提交到 GitHub。
