# No Empty Legs（不空驶）— 戴森球计划星际运输船顺路带货 Mod

让星际物流运输船少空跑，只改星际运输船（跨行星 / 跨星系）：

- **去程顺路带货**：A 站的星际运输船原本要空船出发去 B 站取货，启航前先看看 A 站有没有 B 站需要的货；有就装上带到 B，卸货后再取原本要取的货回 A。
- **返程顺路带货**：A 站的船把货送到 B 站并卸完后，看看 B 站有没有 A 站需要的货；有就装上带回 A，不再空载返航。
- **不要求装满**：可装数量只要 **大于 0** 就会带（1 个、3 个、6 个、几十个都行），补齐原版顺路带货覆盖不到的零头。
- **行星内物流无人机（小船）不改**：从 1.1.1 起已完整移除小船补货逻辑，完全交给原版。

适用游戏版本：**0.10.35.29659**（已实测）。依赖：BepInEx 5.4.x（实测 5.4.17），自带 Harmony，无其他前置。

---

## 效果示例

星际运输船（A、B 两座星际物流塔位于不同行星）：

| 物流站 | 物品 a | 物品 b |
|---|---|---|
| A 站 | 星际**供应** | 星际**需求** |
| B 站 | 星际**需求** | 星际**供应** |

- A 的船 1 装着 a 到 B，卸完 a 后，B 中只要还有可装的 b（哪怕只有 3 个），就装上带回 A。
- A 的船 2 原本要空船去 B 取 b；启航前发现 A 有 a、B 也需要 a，就先装 a 去 B，卸下 a 后再装 b 回 A。
- 反过来，B 的船也一样。哪座塔的船执行任务，就由哪座塔“顺路带货”。

> 必须先在物流站把物品槽位设置为对应的 **星际供应 / 星际需求**，并且原版已允许这对物流站配对（没有被航路封禁、优先级/专属设置允许）。Mod 不会把本站不供应、或目的站不需求的物品塞上船。同一星球上的行星内物流走的是无人机（小船），本 Mod 不处理。

---

## 为什么没有行星内小船？

原版行星内无人机（小船）本来就带有顺路带货，而且返程比大船宽松：

- 小船**载货到达目的站并卸货后**，原版就会检查目的站有没有本站需要的货；只要目的站该物品有可装量（**> 0 即可，零头也带**，最多装到小飞机容量），就会顺手带回。
- 小船去程也有反向配对带货，只是要求可装量超过起送阈值 `(droneCarries - 1) × deliveryDrones / 100`（默认 `deliveryDrones = 10`，约 10%）。
- 星际运输船（大船）则不同：返程要求整船量，去程默认起送量 `deliveryShips = 100`，所以大船更需要本 Mod 补零头。

1.1.0 曾实验性加入小船的去程/返程补货，但复查后确认与原版自带的返程带货重复，还额外介入了本地订单/预留。**1.1.1 已把相关 Hook、选货代码、配置项全部删除**，不再挂钩 `InternalTickLocal`；小船完全按原版运行。1.1.2 仅因 Thunderstore 上 1.1.1 版本号已被占用而升版重发，无功能变化。

---

## 和原版自带的“顺路带货”有什么区别？

0.10.30 之后的原版已经有部分顺路带货逻辑（官方开发日志也提到去程“顺手送一点”、返程“顺点什么回去”），但条件比较严格。本 Mod 是在原版基础上补全：

1. **星际运输船返程**：原版卸货后要求目的站供给槽的库存、远程可用量、总可用量**都达到整船装载量**才会顺路装货，否则空船返回。本 Mod 接受任意 `> 0` 的可装量，包括只有几个的零头。
2. **星际运输船去程**：原版只有在同一个优先级分组里找到反向配对、且数量达到“运输船起送量”阈值时才会把空船改成重载出发。本 Mod 对所有已经进入待起飞阶段（`stage = -2`）的空船再检查一次：只要本站可供、目的站有需求，就装货出发。
3. **更完整的优先级扫描**：按原版允许的分组顺序（常规塔：1 点对点 → 2 行星航路 → 3 恒星系航路 → 4 同组 → 5 普通配对；专属/仅航路：1~4；忽略：0）找货，高优先级分组没货时才轮到低优先级分组。

Mod **不会改变**：航程、目的地、耗电、翘曲器消耗、原版派不派船的决定；不改站点起送量设置本身，但**补装零头时按设计不要求达到起送量**（否则零头永远装不上）。原版自己能装满/自己顺路带货的整船货照原版走。

---

## 安装

1. 确保游戏目录已有 **BepInEx 5.4.x**（本机为 `Dyson Sphere Program\BepInEx`）。
2. 把 `BepInEx/plugins/NoEmptyLegs/DspNoEmptyLegs.dll` 放进：
   ```
   <戴森球计划安装目录>\BepInEx\plugins\NoEmptyLegs\
   ```
   （`DspNoEmptyLegs.pdb` 可选，只用于报错时显示行号。）
3. 启动游戏，检查 `BepInEx\LogOutput.log`，应出现：
   ```
   [Info   :   BepInEx] Loading [No Empty Legs 1.1.2]
   [Info   :No Empty Legs] No Empty Legs 1.1.2 loaded. Outbound=on, Return=on, VerboseLog=off. Planetary drones are left to vanilla logistics (no drone hooks installed).
   ```
4. 首次启动会生成配置文件 `BepInEx\config\local.dsp.noempty.legs.cfg`。**从 1.1.0 升级时**：旧配置里的 `LocalOutboundBackfill` / `LocalReturnBackfill` 不再读取，可手动删除整个旧配置文件让游戏重新生成。

本机已经安装好并可直接进游戏使用。

### 卸载

删除 `BepInEx\plugins\NoEmptyLegs\` 文件夹即可。Mod 不写入任何自定义存档数据，在途运输船也是按原版标准订单状态记录的；卸载后读档不会损坏存档。

---

## 配置

文件：`BepInEx\config\local.dsp.noempty.legs.cfg`

| 配置项 | 默认 | 说明 |
|---|---|---|
| `[General] Enabled` | `true` | 总开关；`false` 时完全按原版逻辑运行 |
| `[General] OutboundBackfill` | `true` | 星际运输船去程空载带货 |
| `[General] ReturnBackfill` | `true` | 星际运输船返程带货（含不足整船的零头） |
| `[Diagnostics] VerboseLog` | `false` | 每次顺路装货时在日志中记录：`[顺路带货] 去程/返程：... 物品#ID ×数量`，排查问题时打开 |

改配置后建议重启游戏生效。

---

## 工作原理（给想看代码的人）

只用两个 Harmony Postfix，没有 Transpiler，不改原版 IL，也不碰行星内无人机的 `InternalTickLocal`：

1. **`StationComponent.DetermineDispatch` Postfix（星际去程）**
   - 找到本站处于 `stage = -2`、`direction > 0`、货舱为空（`itemCount == 0`）的待起飞船。
   - 用本站 `remotePairs` 中允许的优先级分组，找“本站供给 → 目的站需求”的配对，数量和本站可用量、目的站剩余需求取最小值（至少 1 个）。
   - 把原来的“空船去取货”订单释放（还原本站需求槽和目的站供给槽的 `remoteOrder`），改写成一次与原版 `DispatchSupplyShip` 完全同构的重载出发：
     - 扣本站供给槽库存和增产点数（`split_inc` 同款分配），
     - 增加目的站需求槽的 `remoteOrder` 预留，
     - 写入船货和 `workShipOrders`。
   - 船到目的站后由原版卸货并自动进入返程装货流程。

2. **`StationComponent.InternalTickRemote` Postfix（星际返程）**
   - 找到 `stage == 2`、`direction < 0`、货舱为空的船——它已停靠在目的站、卸完货，正处于起飞前的停靠倒计时。
   - 在目的站的供给槽和本站的需求槽之间找“目的站供给 → 本站需求”的配对，能装多少装多少（> 0）。
   - 按原版卸货后装货的订单格式写入 `workShipOrders`，并预留本站需求槽 `remoteOrder`；船到本站后由原版自动卸货并释放预留。
   - 原版自己在到达帧已经装走整船返程货的船不会被重复处理。

3. **不会装的东西 / 不会做的事**
   - 不把 `1210`（空间翘曲器）当普通货物装上船（避免和物流塔自动补充翘曲器冲突）；`inc` 增产点数会随货精确拆分转移。
   - 不绕路：只在本船原本就要去的两座站之间找货。
   - 不强行调用原版私有方法、不加新建筑/物品、不依赖 `DSPModSave`。
   - 所有库存/预留修改都在 `lock (storage)` 下完成，并重新校验实时数量。
   - 两个 Hook 都包了异常保护：即使遇到异常存档数据，也只会记录一次错误并跳过本帧，不会打断游戏 Tick。
   - 在途重匹配（`RematchRemotePairs`）看到的是原版标准形状的订单，所以中途改物流塔设置、拆塔、改航线时，原版的重匹配逻辑能正常处理这些船。

---

## 常见问题

**Q：为什么有的船还是空的？**
A：本 Mod 只给“本来就空着飞”的星际运输船补货，且必须同时满足：本站有可用供给（对应供应槽、未被其他订单预留）、目的站有未满足的需求、这对站出现在允许的配对列表中。如果目的站根本不需求任何本站能供的货，或货物已被别的船订完，那它当然还是空载。两座站需在不同星球且设置“星际供应/星际需求”。

**Q：会处理行星内小飞机吗？**
A：不会。1.1.1 起小船部分已完全移除。原版小船载货卸货后本来就能把目的站任意 `> 0` 的返程货带回来；Mod 只处理星际运输船。

**Q：会影响原版的全船装载行为吗？**
A：原版自己能装满或自己按整船顺路带货的，照原版走；本 Mod 只处理原版处理完后仍空舱的航段。航路封禁、专属配对、同组优先级、翘曲器必需等规则不变，也不改站点起送量设置本身；但补装零头时不要求达到起送量（这正是本 Mod 的作用）。

**Q：会多耗电或翘曲器吗？**
A：不会。航程和目的地与原版决定完全一致，耗电、翘曲器携带/消耗规则不变。

**Q：为什么日志里有时只看到返程、没看到去程？**
A：那说明这个存档里对应方向暂时没有“空载出发去取货”的场景，或者原版已经用同类逻辑把空载船改派成载货出发了。去程与返程各自有开关，可以按需关闭。

**Q：会影响存档 / 联机吗？**
A：不写自定义存档数据，不改 `StationComponent` 的持久化字段格式，只是在运行时把船的状态改成原版本来就允许的标准订单。联机（Nebula）未实测，多人同步服请先在测试档验证。

---

## 构建与测试

需要 .NET SDK 8（开发时用便携版 SDK 8.0.428），游戏目录默认为 Steam 默认安装路径，可用 `-p:GameDir=...` 覆盖。

```powershell
# 编译（生成 bin\Release\DspNoEmptyLegs.dll）
dotnet build DspNoEmptyLegs.csproj -c Release

# 编译、复制到 dist 并直接安装到游戏
dotnet build DspNoEmptyLegs.csproj -c Release -p:InstallToGame=true -p:CopyDist=true

# 运行核心选货逻辑单元测试（19 项）
dotnet run --project tests/HaulCoreTests.csproj -c Release
```

工程引用 BepInEx NuGet 源里的 `DysonSphereProgram.GameLibs 0.10.35.29659-r.0` 与 `UnityEngine.Modules 2022.3.62`，并直接引用本机 `BepInEx\core\BepInEx.dll`（5.4.17.0）和 `0Harmony.dll`，所以启动时不会出现 BepInEx 版本不匹配警告。

### 已做验证

- **单元测试 19/19 通过**：分组顺序、`split_inc` 全量穷举对拍、供应/需求预留、部分装载、翘曲器排除、游标轮转、多船依次预留不超卖、异常输入等；1.1.1 已移除全部本地小船测试。
- **1.1.2 游戏内加载测试**（0.10.35.29659，BepInEx 5.4.17）：插件成功加载，输出 `No Empty Legs 1.1.2 loaded. Outbound=on, Return=on, VerboseLog=on. Planetary drones are left to vanilla logistics (no drone hooks installed).`；无本 Mod 异常，日志中无任何行星内 Hook 记录。见 `tests/evidence/test-run-7-v112-smoke.log`（1.1.1 的同项测试见 `tests/evidence/test-run-6-v111-smoke.log`）。
- **星际运输船实测**（1.0.0 / 1.1.0 时期，远程 Hook 代码与 1.1.2 相同）：载入一个多座星际物流塔运行中的存档约 1.5 分钟，触发 10 次星际顺路带货（5 次去程、5 次返程），包含 `×1`、`×2`、`×3`、`×6`、`×19` 等明显不足整船的装载，日志无本 Mod 异常或报错。见 `tests/evidence/test-run-2-final.log`、`tests/evidence/test-run-3-v11-remote.log`。

> 测试使用的是测试存档；原始 `5.dsv` 未被改写，备份在 `backup/` 目录。

### 发布产物

- `dist/NoEmptyLegs-1.1.2-BepInEx.zip`：手动安装包，直接解压到游戏根目录即可（含 `BepInEx/plugins/NoEmptyLegs/DspNoEmptyLegs.dll` 和本说明）。
- `dist/NoEmptyLegs-1.1.2-Thunderstore.zip`：Thunderstore / r2modman 格式包（`manifest.json`、`icon.png`、`README.md`、`CHANGELOG.md`、`LICENSE`、`plugins/DspNoEmptyLegs/DspNoEmptyLegs.dll`）。
- `dist/plugins/DspNoEmptyLegs/DspNoEmptyLegs.dll`：单独的插件 DLL。

---

## 目录结构

```
DspNoEmptyLegs/
├─ src/
│  ├─ Plugin.cs          BepInEx 入口、配置
│  ├─ HaulCore.cs        与游戏类型解耦的选货/预留/增产点数计算（可单元测试）
│  └─ HaulPatches.cs     两个 Harmony Postfix 与订单改写（星际去/返程）
├─ tests/
│  ├─ HaulCoreTests.csproj
│  ├─ HaulCoreTests.cs
│  └─ evidence/          游戏内实测与冒烟日志
├─ DspNoEmptyLegs.csproj
├─ README.md
├─ CHANGELOG.md
├─ manifest.json
├─ icon.png
├─ LICENSE
└─ dist/                 打包产物
```

## 许可

MIT
