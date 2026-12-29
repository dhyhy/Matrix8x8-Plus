# Matrix8x8 Plus

Windows 64 位 · Voicemeeter Potato · 八个独立 BUS 标签页

## 托盘和开机启动

单击托盘图标打开主窗口，点窗口右上角的 × 收入托盘，音频继续运行。再次打开 Matrix8x8Plus.exe 也能唤回窗口。右键托盘图标可以连接或断开音频、开关自动上混、选择开机启动方式。退出时可只退出界面，或连同音频核心一起停止。

“开机启动”在当前 Windows 用户登录后运行。首次解压不会自行注册。请把整包解压到固定位置再设置。移动程序后，从新目录重新设置一次即可。

| 右键托盘 → 开机启动 | 命令行 | 启动效果 |
| --- | --- | --- |
| 只显示托盘图标 | `MatrixCLI.exe startup tray` | 不弹主窗口，托盘可操控 |
| 显示主窗口 | `MatrixCLI.exe startup window` | 显示窗口和托盘图标 |
| 仅运行核心 | `MatrixCLI.exe startup core` | 没有窗口或托盘，可随时打开 GUI 或用 CLI 控制 |
| 关闭 | `MatrixCLI.exe startup off` | 取消下次登录启动，不停止本次运行 |

用 `MatrixCLI.exe startup status` 查看当前设置。三种登录启动模式都会载入上次矩阵和自动上混开关并尝试连接音频。若 Voicemeeter 尚未就绪，约每 3 秒重试，直到首次接通、手动取消等待或退出核心。手动打开 GUI 仍默认先检查路由再连接。请勿同时启动原版 Matrix 8，它也会占用 OUT 接口。

## 自动上混

首次使用默认关闭。退出旧版 MatrixMulti 或原版 Matrix 8，保持 Voicemeeter Potato 运行。若旧版 MatrixCore 仍在运行，可先关掉旧版窗口并运行 `MatrixCLI.exe stop`。整包解压后打开 Matrix8x8Plus.exe。点击顶部“自动上混”文字或状态直接开关，只有右侧箭头进入设置。选好模式和检测来源，点“保存并启用”，检查路由后点“连接音频”。收进托盘后后台核心继续检测。它直接读取 Voicemeeter，无需安装或运行 VMLevels。

**A3 低音补偿** 适合 A3 接后环绕和低音炮的配置。把同一个虚拟输入送到 A1 和 A3，保持 A3 的 IN 4 → OUT 4 为 100%，确认设备的第 4 路为 LFE。无需修改 IN 5 → OUT 1 和 IN 6 → OUT 2，也不用把 IN 1、2 直接连到 OUT 4。启用补偿时，程序将 A3 的左右输入取平均，经 120 Hz 四阶低通后以 −12 dB 混入 OUT 4。补偿随 IN 4 → OUT 4 的增益变化，清零该格也会关掉补偿。原生 LFE 保留，其他输出不变。检测来源只用于判断，实际补偿使用 A3 上混合后的左右输入。请留意同样送到 A3 的其他音源。

**切换整套预设** 需要先保存两份预设。选择原生和上混各自的槽位。切换会应用整套八页矩阵，保留当前编辑页，不改写快存槽。此模式中手动改路由会暂停自动切换，用 `auto resume` 可恢复。

**手动接管** 在任一模式下，点击主窗口的矩阵预设或执行 `load 1` 成功后，自动上混会彻底关闭，重启后也保持关闭。需要重新启用时点“保存并启用”或执行 `auto on`。自动调用预设、点空位、改名和切换 BUS 标签页不会关闭自动上混。

### 查看状态和保存上混配置

将鼠标移到设置名称、输入框或按钮上，窗口下方会显示相应说明。灰色选项也有提示。主窗口底部显示后台的判断、倒计时和路由。蓝色“自动低通”表示补偿通路已开启，直通百分比单独显示。橙色“补偿关闭”表示 A3 的 IN 4 → OUT 4 为零，即使已检测到立体声也没有低通补偿。这里显示路由状态，实际输出电平随音源变化。

在“自动上混”窗口调好参数，点“另存为…”保存一份命名配置。下拉选择配置后可先检查参数，点“更新”覆盖该配置，点“保存并启用”才应用到后台。“删除”会保留备份。配置单独存放在“文档\Matrix8x8-Multi\AutoProfiles”，只含上混参数和预设槽位编号，不含矩阵、检测状态或启用开关。矩阵槽位内容改变后，原编号会指向更新后的矩阵。

使用新版核心时，`auto list` 列出命名配置，`auto save 电影` 保存当前上混参数，`auto load 电影` 立即应用并启用该配置。普通的 `load 电影` 则是手动调用矩阵预设。

### 判断规则

默认读取 VAIO 推子前的 8 路电平，可改为 AUX 或 VAIO3。以 Voicemeeter API 返回的线性电平为准，读数大于零就算有信号。读数无效时暂停检测。绿色指示灯代表当前有信号，橙色代表最近触发原生锁定、现在已静音的声道。关闭或暂停检测时不采样。

- 第 3–8 路任一路读数大于零，立即切回原生并锁定。即使之后仅有左右声道活动，仍保持原生。
- 8 路读数全部为零时，保持当前路由。连续静音 5 秒解除原生锁定。静音期间不会触发上混，静音也会清空立体声等待计时。
- 未锁定时，仅第 1 或 2 路有活动且持续 15 秒，才启用低音补偿或调用上混预设。

判断依据是电平，无法读取影片的声道格式。长静音后如果多声道影片仅有前两路连续响满 15 秒，可能暂时触发补偿。可延长静音解锁时间或上混等待时间。配置保存在“文档\Matrix8x8-Multi\AutoMix.json”，锁定与暂停状态只在本次连接有效。

极弱的残留信号也会算作活动。如果一直无法解锁，可看绿色指示灯定位哪一路没有归零。旧配置中的 threshold 字段会被忽略。旧脚本仍可传入原有范围的 `--threshold`，程序会返回提示并忽略该参数。新版核心的 `auto status` 返回 detection 为 nonzero，lockMask 标记最近触发原生锁定的声道。

### 命令行示例

```powershell
.\MatrixCLI.exe start --offline
.\MatrixCLI.exe auto sub --source VAIO --hold 15000 --reset 5000 --hz 120 --gain -12
.\MatrixCLI.exe connect
.\MatrixCLI.exe auto status
```

时间参数使用毫秒。若已保存原生 1 号和上混 2 号，可用 `auto presets 1 2` 切换模式。`auto pause` 临时暂停，`auto resume` 重新开始判断，`auto off` 关闭，`auto on` 恢复上次模式。状态 JSON 的 autoMix 包含 settings、state、locked、activeMask、remainingMs 和 route。activeMask 的最低位表示第 1 路。

## 直接用 CLI 启动

退出旧版 MatrixMulti 或原版 Matrix 8，保持 Voicemeeter Potato 运行。解压后保持 MatrixCLI.exe、MatrixCore.exe 和 MatrixAudio.dll 在同一目录。Matrix8x8Plus.exe 是可选的图形客户端。无需安装服务或打开窗口。

在解压目录打开 PowerShell。首次使用可先调低监听音量，检查配置再接通。

```powershell
.\MatrixCLI.exe start --offline
.\MatrixCLI.exe list
.\MatrixCLI.exe get A3
.\MatrixCLI.exe connect
.\MatrixCLI.exe status
```

已有合适配置时，直接运行 `.\MatrixCLI.exe start`。收到成功返回后，可关闭终端，后台音频继续。重复 start 复用现有进程。每次会先检查是否收到了 Voicemeeter 音频回调。运行 `.\MatrixCLI.exe stop` 断开音频并退出核心。普通 start 不修改开机启动设置。

## 打开图形界面

Matrix8x8Plus.exe 会连接现有核心。若尚无核心，它会启动一个未接通音频的核心。检查设置后可点击“连接音频”。**关掉 GUI 后核心继续运行**，再次打开会同步当前配置。要停止路由，点“断开连接”或使用 CLI 的 disconnect。要退出核心，使用 stop。

配置兼容上一版。首次运行若没有 Current.xml，程序会读取“文档\Voicemeeter\Matrix8x8Config.xml”，把原版矩阵放到对应页，其余页直通，并将这套设置存入空的 01 槽。若旧版尚未退出，新版会报接口占用或未响应，以避免两个进程同时修改配置。切回旧版前请先退出新版窗口并执行 stop。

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

矩阵格子只控制增益。直接把全频信号送到 OUT 4 会保留全频内容。需要低通时请使用上面的“A3 低音补偿”。实际声道用途以系统配置为准。

## 八个快存按钮

- 点击名称立即调用整套八页配置，不询问。右键名称可改名。
- 点击右侧的磁盘图标快存到对应位置，覆盖时保留上一版本为 .bak。切换时使用约 10 毫秒增益过渡。
- 默认不注册任何快捷键。点“目录”打开“文档\Matrix8x8-Multi”。每个按钮对应一份 Preset-1.xml 至 Preset-8.xml 文件。当前状态另存为 Current.xml，下次启动自动恢复。
- 导出 XML 会保存全部八页。导入新版 XML 会调用整套配置。导入原版 XML 仅替换原版保存的 BUS。若要恢复备份，复制 .bak 为新的 .xml 文件再导入。

## 命令行控制

下列命令可分别使用。核心接通音频后，路由和预设的修改直接生效，不弹窗、不绑定快捷键。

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
| start | 启动或复用后台核心，并接通音频。 |
| start --offline | 启动后台核心但不主动接通音频。已经接通时保持连接。 |
| stop | 断开音频并退出核心。 |
| status | 返回核心是否运行、进程号、连接状态、已处理的音频块数、当前标签、匹配槽位和配置目录。 |
| tab A3 | 切换 GUI 所选标签，不修改增益。 |
| rename 2 电影 | 修改预设名称，不改变其路由。 |
| list | 返回 8 个槽位的编号、名称和当前选中状态。 |
| get A3 | 返回 A3 全部非零路由。加上 IN、OUT 两个编号可查单格，包括零值。 |
| set BUS IN OUT 百分比 | 每四项为一组，可跨多个 BUS 一次提交。编号从 1 开始，百分比为 0 至 100，支持小数点，不带百分号。任意一组无效则全部不生效。同一格重复指定时以最后一组为准。 |
| save 槽位 [名称] | 直接保存整套矩阵。不写名称时保留已有名称。修改路由只更新 Current.xml，执行 save 才覆盖预设。 |
| load 槽位或名称 | 直接加载整套八页。纯数字按槽位处理，同名时请用槽位号。 |
| clear A3 | 将该页所有增益清零，整页静音。 |
| reset A3 | 将该页恢复为一对一直通。 |
| import 路径 | 加载新版 XML 或原版 Matrix 8 的 XML。原版文件只影响其指定的一页。 |
| export 路径 | 导出独立 XML，已有文件会备份后覆盖。 |
| undo | 撤销当前核心的上一笔路由修改，批量 set 作为一步。 |
| connect、disconnect | 接通或断开音频。connect 可启动核心，disconnect 保留核心。 |
| --help | 打印命令帮助。 |

CLI 与 GUI 都向同一个核心发送命令，通信限制在本机当前用户会话。核心未运行时仍能离线编辑或调用预设，写入 Current.xml 供下次启动使用。撤销记录只存在于核心运行期间。

命令向标准输出返回一行 UTF-8 JSON，帮助命令除外。退出码 0 表示成功，2 表示参数不正确或预设不存在，1 表示执行或通信失败。running 表示后台核心正在运行，corePid 表示其进程号。connected 为 true 时才会处理实际音频。status 的 data.blocks 应随时间递增。如果音频中断，先检查 warning 和 Voicemeeter，再调用 connect。

## 自动化示例

以下脚本从已有的 1 号预设开始。在核心关闭时先加载预设，再接通音频，避免先听到上一套配置。若已接通，load 会立即切换路由。1 号槽位需要已有存档。

```powershell
$cli = Join-Path $PWD 'MatrixCLI.exe'
function Invoke-Matrix {
    $reply = & $cli @args | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw $reply.error }
    $reply
}
Invoke-Matrix load 1
Invoke-Matrix start
Invoke-Matrix status
```

```python
import json
import subprocess
from pathlib import Path

cli = Path.cwd() / "MatrixCLI.exe"

def matrix(*args):
    result = subprocess.run([str(cli), *map(str, args)], capture_output=True,
                            encoding="utf-8", timeout=20)
    reply = json.loads(result.stdout)
    if result.returncode:
        raise RuntimeError(reply["error"])
    return reply

matrix("load", 1)
matrix("start")
print(matrix("status"))
```

## 源码与测试

本地 Git 仓库的 matrix8x8/multi 目录含音频引擎、界面和配置读写源码。运行根目录 build.cmd，使用带 C++ x64 工具链的 Visual Studio、Windows SDK、.NET Framework 4.8 和 PowerShell 7 构建。脚本在 bin 中生成程序，同时执行原生 DSP、离线界面和隔离 CLI 进程测试。测试使用独立目录和模拟的 OUT 设备，不接管实际硬件。发布包不包含测试设备。

基于 [VB-Audio Voicemeeter SDK](https://github.com/vburel2018/Voicemeeter-SDK/tree/63578cc/matrix8x8) 的独立修改版。详见随附 LICENSE。VoicemeeterRemote64.dll 由本机 Voicemeeter 提供，按当前电脑的默认安装路径读取。
