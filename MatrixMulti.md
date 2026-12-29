# Matrix 8×8 Multi

Windows 64 位 · Voicemeeter Potato · 八个独立 BUS 标签页

## 运行

1. 让 Voicemeeter Potato 保持运行，正常退出原版 Matrix 8。两个程序共用同一个 OUT 音频接口。
2. 打开 MatrixMulti.exe，保留旁边的 MatrixAudio.dll。新版默认离线。首次启动读取“文档\Voicemeeter\Matrix8x8Config.xml”，把原版的矩阵放到对应页，其余页一对一直通，并将这套设置存入空的 01 槽。若打开新版后才退出旧版，可再次使用“导入 XML”。
3. 调低监听音量，核对路由后点“连接音频”。连接后八页同时生效。最小化可以继续运行，断开或退出后恢复 Voicemeeter 未经过矩阵的信号。切回原版前先断开新版。

## 八个独立标签页

顶部 BUS A1 至 BUS A5、BUS B1 至 BUS B3 各有一张 8×8 矩阵。单击标签只切换编辑视图。每页的 IN 1–8 是该 BUS 自己的输入，OUT 1–8 是同一 BUS 的输出。各页互不串音，也不会在切页时停用。

例如在 A3 页保留 IN 5 → OUT 1、IN 6 → OUT 2、IN 4 → OUT 4。切到 A1 编辑其他映射时，A3 继续工作。如果同一份音源要进入两页，先在 Voicemeeter 的输入条上把它送到 A1 和 A3。页面不会直接读取另一条 BUS 的推子后信号。

| 操作 | 结果 |
| --- | --- |
| 单击格子 | 零增益时设为 100%，有增益时清零。 |
| 右键格子 | 输入 0 到 100 的百分比，支持小数。 |
| 滚动鼠标滚轮 | 每次微调 5 个百分点。 |
| 同一列开启多格 | 同一输入同时送往多个输出，每条连线独立调节。 |
| 同一行开启多格 | 多个输入混合到同一个输出。橙色提示增益总和大于 100%，可能削波。 |
| 清空本页 | 当前页全部静音。 |
| 重置本页 | 当前页恢复一对一直通。 |
| 撤销 | 返回上一步编辑或调用前的矩阵。已写入的预设文件不受影响。 |

这是静态增益矩阵。IN 4 对应常见多声道布局中的 LFE。把全频信号送到该位置不会自动执行低通或判断原生 LFE 是否静音。实际声道用途以系统配置为准。

## 八个快存按钮

- 点击名称立即调用整套八页配置，不询问。右键名称可改名。
- 点击右侧的磁盘图标快存到对应位置，覆盖时保留上一版本为 .bak。切换时使用约 10 毫秒增益过渡。
- 默认不注册任何快捷键。点“目录”打开“文档\Matrix8x8-Multi”。每个按钮对应一份 Preset-1.xml 至 Preset-8.xml 文件。当前状态另存为 Current.xml，下次启动自动恢复。
- 导出 XML 会保存全部八页。导入新版 XML 会调用整套配置。导入原版 XML 仅替换原版保存的 BUS。若要恢复备份，复制 .bak 为新的 .xml 文件再导入。

## 命令行控制

升级时先退出旧版 MatrixMulti。旧窗口没有命令接口，遇到旧窗口时 CLI 会报错并保留配置。新版继续使用原来的配置目录。不要同时打开两个版本。

在包含 MatrixCLI.exe 的目录里打开 PowerShell。下列命令可以分别使用。要让切换立即改变声音，请先打开同目录的 MatrixMulti.exe 并接通音频。也可以在窗口打开后运行 connect。关闭窗口时可以预先编辑下次启动的路由。

```powershell
# 查看状态及全部预设
.\MatrixCLI.exe status
.\MatrixCLI.exe list

# 查询 A3 的 IN 5 到 OUT 1 的百分比
.\MatrixCLI.exe get A3 5 1

# 一次调整两格，分别将 IN 5 送到 OUT 1、IN 6 送到 OUT 2
.\MatrixCLI.exe set A3 5 1 80 A3 6 2 80

# 把八页全部快存到 2 号槽，已存在时覆盖，保留 .bak
.\MatrixCLI.exe save 2 "后环绕 电影"

# 按编号或名称直接调用，不弹确认框
.\MatrixCLI.exe load 1
.\MatrixCLI.exe load "后环绕 电影"

# 导出和载入独立 XML 文件
.\MatrixCLI.exe export ".\我的配置.xml"
.\MatrixCLI.exe import ".\我的配置.xml"
```

| 命令 | 行为 |
| --- | --- |
| status | 返回窗口是否运行、音频是否连接、当前标签、匹配槽位和配置目录。 |
| list | 返回 8 个槽位的编号、名称和当前选中状态。 |
| get A3 | 返回 A3 全部非零路由。加上 IN、OUT 两个编号可查单格，包括零值。 |
| set BUS IN OUT 百分比 | 每四项为一组，可跨多个 BUS 一次提交。编号从 1 开始，百分比为 0 至 100，支持小数点，不带百分号。任意一组无效则全部不生效。同一格重复指定时以最后一组为准。 |
| save 槽位 [名称] | 直接保存整套矩阵。不写名称时保留已有名称。修改路由只更新 Current.xml，执行 save 才覆盖预设。 |
| load 槽位或名称 | 直接加载整套八页。纯数字按槽位处理，同名时请用槽位号。 |
| clear A3 | 将该页所有增益清零，整页静音。 |
| reset A3 | 将该页恢复为一对一直通。 |
| import 路径 | 加载新版 XML 或原版 Matrix 8 的 XML。原版文件只影响其指定的一页。 |
| export 路径 | 导出独立 XML，已有文件会备份后覆盖。 |
| undo | 撤销窗口中上一笔路由修改，批量 set 作为一步。 |
| connect、disconnect | 让已打开的窗口接通或断开音频。 |
| --help | 打印命令帮助。 |

窗口运行时，命令通过本用户当前会话的本机命名管道发送。窗口离线时，改动只影响当前配置。窗口关闭时，CLI 直接读写磁盘，不能执行 undo、connect 或 disconnect。CLI 不会自动启动音频或关闭其他程序。

除帮助外，命令向标准输出返回一行 UTF-8 JSON。退出码 0 表示成功，2 表示参数不正确或预设不存在，1 表示执行或通信失败。running 表示 GUI 已打开，connected 表示音频已接通。脚本可用下例判断结果。

```powershell
$result = .\MatrixCLI.exe status | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw $result.error }
if ($result.connected) { .\MatrixCLI.exe load 1 }
```


## 源码与测试

本地 Git 仓库的 matrix8x8/multi 目录含音频引擎、界面和配置读写源码。运行根目录 build.cmd，使用带 C++ x64 工具链的 Visual Studio、Windows SDK 、.NET Framework 4.8 和 PowerShell 7 构建。脚本在 bin 中生成程序，同时执行原生 DSP、离线界面和隔离 CLI 进程测试。测试使用独立目录，不启动音频流。

基于 [VB-Audio Voicemeeter SDK](https://github.com/vburel2018/Voicemeeter-SDK/tree/63578cc/matrix8x8) 的独立修改版。详见随附 LICENSE。VoicemeeterRemote64.dll 由本机 Voicemeeter 提供，按当前电脑的默认安装路径读取。
