# 街口指挥家 BLOCK CONDUCTOR

> 桌上一座嘻哈涂鸦微缩城，你是街口的交通指挥：捏一下换红绿灯、平掌挡住车流、把堵住的车拎起来挪到空路上。车只认灯和你的手，不会自己让车——别让它们撞上，也别让路口堵死。

PICO 手眼 MR 小游戏（只用手势 + 眼动，不用手柄）。一周六款之一，设计方案见 `~/Documents/ChatGPT/游戏demo/六款手眼游戏_1123/06_路口指挥官 CROSSING CHIEF.md`（以文末 v3 补充为准）；开发过程、每轮做法和踩过的坑都在 `Docs/进度.md`。

**同事装机测试**：打出安装包后 `adb install -r` 装到头显，按第 7 节“真机检查清单”逐项打勾。**这一版还没有在真机上跑过**，第 7 节的每一项都需要实测。

---

## 1. 环境

| 项 | 值 |
|---|---|
| Unity | **6000.5.5f1** |
| 渲染 | URP 17.5.0。头显用全局默认的 `Assets/Settings/PC_RPAsset`（画质档没有覆盖）：HDR 关、4×MSAA、单级硬阴影 1024、阴影距离 3.2 m |
| 输入 | Input System 1.19.0 |
| PICO SDK | **PICO Unity Integration SDK 6.0.0**（许可证不允许分发，不入库） |
| 包名 | `com.tripoxr.crossingchief` |
| 产品名 | 街口指挥家（英文系统显示 BLOCK CONDUCTOR，见 `Assets/Plugins/Android/AppName.androidlib/res/values-en`） |

## 2. 放 PICO SDK（新克隆工程必做）

把 SDK 6.0.0 的 `XR` 文件夹复制到工程根目录：

```
CrossingChief/
  PICO-SDK/
    XR/          ← 从 ~/Library/PICO/UnitySDK/6.0.0/PICO-Unity-SDK/XR 复制过来（原版，不用改）
```

`Packages/manifest.json` 里已经写好相对路径引用。**`PICO-SDK/` 已在 `.gitignore` 里，不要提交。**
新克隆后如果打包报错，先把 `Library/Bee` 删掉（里面会留旧的绝对路径）。

## 3. 打开、试玩、打包

```bash
# 打开工程（必须用 Android 目标启动，否则 PICO 的清单处理代码不参与编译，打出来是平面应用）
open -na /Applications/Unity/Hub/Editor/6000.5.5f1/Unity.app --args \
  -projectPath ~/Documents/ChatGPT/CrossingChief -buildTarget Android \
  -logFile /tmp/crossing-logs/editor.log
```

| 场景 | 用途 |
|---|---|
| `Scenes/Game_XR.unity` | 头显场景，**构建列表里唯一的场景**（菜单 街口指挥家/生成头显场景 可重建） |
| `Scenes/Game_Desktop.unity` | 编辑器桌面试玩：鼠标模拟一只手 |
| `Scenes/CityPreview.unity` / `CarShowroom.unity` | 看城市 / 看车 |

**桌面试玩（编辑器 Play）**：打开任何场景点播放都会从 `Game_Desktop` 开始（`Game_XR` 也能直接玩，相机会坐到桌前）。左键按住路面 = 手掌挡车；右键点红绿灯 = 捏一下换向；中键按住车（触控板用 Shift + 左键）= 拎起、拖着走，松开 = 放在车的正下方；鼠标处会显示手的剪影（紫 = 悬停、青柠 = 正在挡车、粉 = 捏）；左下角纸片按钮 = 暂停（`Esc` / `P` 只在编辑器里有效）。游戏界面里不显示这些电脑操作——这是手眼 XR 游戏，鼠标只是开发调试用。数字键 `1`–`9`、`0`、`-`、`=` 直接开第 1–12 关；空格切换自动打；`R` 重开本关。存档要从头来：菜单 街口指挥家/重置存档。直接看全部通关的结局：播放中按 `F`，或菜单 街口指挥家/直接看结局（`F9`）。

**打包**：菜单 街口指挥家/打包 APK；或命令行 `python3 ~/.unity/crossing-tools/cs.py 'CCBuild.BuildApkLater();'`（下一帧开始，结果追加到 `/tmp/crossingchief_build.txt`）。打包脚本会设好 PICO（透视 + 手势 + 眼动）、着色器保底、图标、公司片头（MADE WITH + TRIPO），产品名和版本号（`0.3.MMDD`）也在打包时写入。

## 4. 操作（头显）

全部单手，眼动只做辅助：

| 动作 | 做法 |
|---|---|
| 挡车 | 手掌平着悬在入口的路上方（掌心朝下、四指伸直、离桌面 ≤ 22 cm），这个入口的车就停下 |
| 换灯 | 在红绿灯旁边捏一下（捏合点离灯头 ≤ 7 cm），整个路口换向 |
| 拎车 | 在车上方捏住（≤ 4 cm）拎起来，移到空车道上松手放下（找不到空位就放回附近） |
| 眼动辅助 | 空中捏一下但手边没有灯 / 车时，眼睛看着哪个红绿灯就换哪个 |
| 界面按钮 | 手碰着按钮捏一下；或眼睛看着按钮 + 任意一只手捏 |

**玩中学**：第 1 关教平掌挡车、第 2 关教捏红绿灯、第 4 关教拎车。动的手势贴纸 + 胶带便条；做对一次就收起，以后不再出（重置进度时一起清）。

**桌子**：启动时读 PICO 空间扫描里玩家前面最近的一张桌子。每关按城市底板大小选方案：
- 真实桌子够大 → 城市直接放在桌面上；
- 小一点 → 桌上垫一块胶合板（每边悬出不超过 25%）；
- 没扫描 / 没桌子 / 太小 / 太远（> 1.2 m）→ 玩家面前搭一张虚拟工作台（胶合板 + 两个木马架），台面高度 = 眼高 − 0.78 m（限制在 0.62–0.95 m）。

城市底板：第 1–9 关 1.06 × 0.66 m，第 10–11 关 1.06 × 0.82 m，第 12 关 1.16 × 0.82 m。

## 5. 玩法要点

- 三章 12 关，后面几关是多路口；每个路口一盏灯，捏一下整个路口换向；有防全红。
- 车只认红绿灯和手，不主动让车；撞了是卡通撞车，云里垂下两只吊钩把车吊走。
- 一局的时间 = 一个白天：城市逐渐入夜，城市后上方的纸剪太阳依次换成夕阳、月亮。
- 在限定时间内放行够数就通关；撞车 3 次、或路口堵死 5 秒、或时间到就失败。
- 星级：没撞车且喇叭不超过 2 次（车停着等太久会生气按喇叭）3 星，最多撞 1 次 2 星，其余 1 星；进度存在 PlayerPrefs。
- 凡事有过程：开局台子先搭、城市再从中间长出来；换关 / 回标题时城市从外往里收起，台子再收（换关时台子尺寸不变就不重搭）。

## 6. 调试工具（编辑器，不进播放模式也能跑）

用 `python3 ~/.unity/crossing-tools/cs.py '<C# 语句>'` 在编辑器里执行，编译检查用 `bash ~/.unity/crossing-tools/compile_check.sh`。

| 工具 | 用途 |
|---|---|
| `CrossingChief.EditorTools.CCMenuShot.Check()` | 开始界面 / 选关 / 设置 / 语言切换 11 项按钮自检 |
| `CCTools.SelfTest(null)`（菜单 街口指挥家/逻辑自测） | 规则层 + 桌子方案 43 项自测 |
| `CrossingChief.EditorTools.CCHandTest.Run(关)` | 手势自测：编辑器假手驱动真实的 PicoHands 判定（挡车 / 换灯 / 眼看 + 捏 / 拎车放下 / 多路口不误捏），第 4 关 20 项、第 7、12 关各 21 项 |
| `CCCityAudit.Run()` | 当前城市穿模巡检（楼 / 街具 / 红绿灯 / 屋顶小物 / 车道空间），先 `CCCityPreview.Build(关)` |
| `CCMenuShot.Game(目录, 关, 秒)` | 从玩家视角拍游戏画面 |
| `CCMenuShot.PopFrames / CoachFrames / CrashFrames / SkyShot` | 逐帧拍弹出字 / 手势教学 / 撞车吊走 / 纸片天空 |
| `CCMenuShot.TableShot(目录, 关, "stand/board/real", "时间点")` | 桌子方案的搭建过程 |
| `CCMenuShot.TransitionShot(目录, 从关, 到关(0=标题), "时间点")` | 换关 / 回标题的离场与重搭过程 |
| `CCMenuShot.InkAuditAll(3)` / `IntroBalance(3)` | 纸片上的字离纸边 ≥ 3 mm；开局说明整体视觉居中（新纸片贴图先跑 `Tools/cc_paper_safe.py`） |
| `CCMenuShot.Perf(关, 秒)` | 按头显视场估每帧三角面、绘制调用、阴影图绘制 |
| `CCPerfAudit.Run()` / `Breakdown(关)` | 掉帧巡检：逐帧推进开局 / 游戏中 / 换关 / 结局，量每帧 CPU 和内存垃圾；分系统计时 |
| `CCFontBake.Run()` | 把代码里用到的字预烘进四个字体图集（打包前 `CCBuild.BuildApk` 会自动跑） |
| 菜单 街口指挥家/阴影替身 | 重新生成阴影替身（导入城市时也会自动做） |

头显上的日志：`adb logcat -s Unity`，桌子方案会打一行 `[街口指挥家] 第 N 关桌子方案 …`。

## 7. 真机检查清单（装机后逐项打勾）

**启动**
- [ ] 先出 MADE WITH + TRIPO 片头，再进开始界面；是 MR（看得到真实房间），不是平面窗口
- [ ] 开始界面出现在头前方约 0.75 m，不在地板上、不需要转头找；四个按钮都能捏
- [ ] 设置里切中文 / ENGLISH，标题和按钮跟着换

**桌子**
- [ ] 有扫描、桌子够大：城市放在桌面中心、正面朝人；日志方案是 `real`
- [ ] 桌子偏小：出现胶合板垫板，城市不悬空；方案 `board`
- [ ] 没桌子：木马架 + 胶合板工作台，站着手能舒服够到前半个城，不需要弯腰
- [ ] 第 12 关（最大）城市整体在视野里，不需要大幅转头

**手势**
- [ ] 平掌挡车：每个入口都能挡住；手离开后车恢复通行
- [ ] 捏灯：每个路口都能换向；手离得稍远（约 7 cm）也能捏到，但不会误捏到旁边的灯
- [ ] 拎车：能拎起、跟手、放到空车道；放到不合法的位置会回到附近空位
- [ ] 眼看 + 空中捏：能换到看着的那盏灯
- [ ] 结算按钮：手碰着能捏；城市上方够不到时，眼睛看着 + 捏也能按

**教学与流程**
- [ ] 第 1 / 2 / 4 关教学出现在对的位置，做对一次就收起；再玩这一关不再出现
- [ ] 撞车：两只吊钩把车吊进云里，不穿插
- [ ] 通关 / 失败结算的拼贴、星星、战绩字看得清；下一关 / 重来 / 首页都能走通
- [ ] 换关 / 回标题：城市先收、台子后收，没有两座城叠在一起

**视野与舒适**
- [ ] 后排两角的计分（时间 / 放行数 / 星）坐着和站着都能看到
- [ ] “要堵死了！”等弹出字出现在出事的入口上方，不落在视野边上，也不被楼挡住
- [ ] 纸片天空（太阳 → 夕阳 → 月亮）在城市后上方，不挡计分和路口

**性能与声音**
- [ ] 第 12 关车最多的时候帧率稳定（目标 72 fps），记录最低帧率
- [ ] 看帧时日志：`adb logcat -s Unity | grep 街口指挥家`，每 5 秒一行 `[街口指挥家][帧] 平均 / 最差 / 超预算帧数 / 档`；开机一行 `[性能]`（72 Hz、CPU/GPU 持续高、注视点渲染关）和一行 `[预热]`（组合数、用时）。出现 `连续超预算 → 降一档` 说明 GPU 吃紧（已自动关阴影），记下是第几关
- [ ] 开局城市长出来、换关、第一次撞车、结局烟花这几个时刻没有顿一下
- [ ] 白天 / 夜晚两版音乐切换自然；喇叭、撞车、换灯、放行等音效都有

## 8. 已知限制

- 没有在真机上验证过（手势阈值、桌子扫描、视野、帧率全部是编辑器里的估计）。
- 性能（11-28 掉帧巡检后）：游戏代码每帧平均 0.6–1.0 ms（Mac），开局搭城市 / 换关 / 结局都已分帧，详见 `Docs/进度.md` 末尾。渲染估算第 12 关玩家视角约 1000 次绘制、约 320 个投影、约 59 万三角形（按实际 LOD）。GPU 实际帧时只能真机看日志；持续超预算会自动关实时阴影。再不够的话，下一步是把楼的材质合成图集（改 `Tools/blender/cc_city.py`）
- 音乐、音效全部是 `Tools/cc_audio.py` 程序合成的，没有版权问题。11-26 按头显小扬声器调过频谱（贝斯加谐波、电钢加强、总线去超低频），音效音量按实际响度配平过，但还没人戴头显用耳朵把关。
- 手势自测只覆盖“手的状态 → 游戏动作”这一层；“PICO 关节 → 捏 / 掌心朝向 / 手指伸直”那层依赖真机数据（阈值沿用《筑天》《翠宝出框》真机验证过的值），要在真机清单里测。

## 9. 目录

```
Assets/_CrossingChief/
  Scripts/Runtime/Logic/   规则层（纯 C#，从 Three.js 原型逐行移植）：Sim、Network、Levels、TablePlan、Bots
  Scripts/Runtime/City/    城市与车：CityBuilder（按路网搭城）、CityGrow / CityLeave（进场 / 离场）、CityFx、CarView、CCGame（一局总控）
  Scripts/Runtime/UI/      流程与界面：CCFlow、CCTitleMenu、CCHud、CCCoach（教学）、CCSky（纸片天空）、GraffitiPop
  Scripts/Runtime/XR/      头显：CCXRBoot、PicoHands、CCHandInput、CCRoom（空间扫描）、CCTableRig（桌子方案）、CCMRRig
  Scripts/Editor/          导入管线、打包、截图 / 巡检 / 自测工具
  Shaders/                 ToyPaint（搪胶玩具质感 + 律动回弹）、ToyOutline（车描边）、Sticker（贴纸 / 界面）、SoftShadow
  Art/                     模型、贴图、材质、预制体、CityKit（名字 → 预制体清单）、字体、音频
Tools/                     Blender 程序建模（blender/cc_*.py）、贴图 / 涂鸦 / 界面素材 / 音频生成脚本
ArtSource/                 美术原始素材（只收录公司标志原件等，其余不入库）
Docs/进度.md               开发记录（每轮做法、坑、用户确认过的设计）
```

## 10. 第三方素材与许可

| 素材 | 来源 | 许可 |
|---|---|---|
| 字体 Bungee、Covered By Your Grace、霞鹜文楷 LXGW WenKai、站酷快乐体 ZCOOL KuaiLe | Google Fonts / 作者仓库 | SIL OFL 1.1，许可证在 `Assets/_CrossingChief/Art/Fonts/*-OFL.txt` |
| Liberation Sans | TextMesh Pro 自带 | SIL OFL 1.1 |
| 音乐、音效 | `Tools/cc_audio.py` 程序合成，无采样 | 自有，可商用 |
| 楼、车、街具、道具模型 | Blender 程序建模（`Tools/blender/`） | 自有 |
| 涂鸦、界面贴纸、标题字 | Tripo 生图 + 脚本处理 | 公司自有工具生成 |
| TRIPO 标志 | 公司品牌 | 按品牌规范使用 |

## 11. 协作

- 一个游戏一个 git 仓库；推送远程前先和负责人确认。
- 改了城市生成（`CityBuilder`）或重新导入模型后，跑一遍 12 关穿模巡检和 `CCMenuShot.Check()`。
- 截图自查时把图缩小再看（过大的图会让对话请求失败）。
