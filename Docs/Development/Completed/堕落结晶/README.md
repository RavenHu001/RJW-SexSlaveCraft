# 堕落结晶 · 第 16.2 项实施索引

[2.5.7 开发版](../../../Releases/2.5.7/2.5.7版本验证.md)在原舱体上新增四项研究与八项改造，见[转化舱扩展实施与验收](淫堕转化舱扩展实施与验收.md)。

第 1～4 步随 PR #55 合入 1.7 主线，归入 2.5.5 开发版。后续实现随 PR #56（`30f369f4`）合入主线，归入 2.5.6 正式版。[第 5～7 步验证](../../../Releases/2.5.6/2.5.6版本验证.md) · [第 1～4 步归并](../../../Releases/2.5.5/2.5.5开发归并核对.md) · [七步设计归档](../../../Design/Archive/堕落结晶与跨时代应用设计草案.md#ssc-crystal-development-stages) · [独立复测](../../Verification/README.md#ssc-256-open-checks)

<a id="ssc-crystal-followup"></a>

<a id="后续分支实施与验收导航"></a>

## 后续实施与验收导航

| 范围 | 实施记录 | 设计依据 |
| --- | --- | --- |
| 第 5 步 | [工业照灯、合并预览与通电泛光](#ssc-crystal-lamp-runtime) | [照灯设计](../../../Design/Archive/堕落结晶与跨时代应用设计草案.md#ssc-crystal-lamp) |
| 第 6 步 | [转化舱首批六步](淫堕转化舱首批实施与验收.md) | [首批机制](../../../Design/Archive/淫堕转化舱设计.md)，随 2.5.6 正式发布 |
| 第 6 步扩展 | [四项研究实施与验收](淫堕转化舱扩展实施与验收.md) | 2026-12-22 完成本阶段开发。[项目与价格](../../../Design/Archive/淫堕转化舱后续研究与改造.md) · [复测场景](淫堕转化舱扩展实施与验收.md#ssc-pod-rechecks) |
| 第 7 步 | [极致项圈及穿戴状态](#ssc-crystal-collar-runtime) | [项圈设计](../../../Design/Archive/堕落结晶项圈设计.md) |
| 跨装备与催眠 | [主人免疫与催眠适应](#ssc-crystal-hypnosis-roles) | [资格和阶段效果](../../../Design/Archive/堕落结晶与跨时代应用设计草案.md#ssc-crystal-hypnosis-roles) |

<a id="ssc-pod-charm-runtime"></a>

## 转化舱 · 魅力特质塑造实机反馈

2026-12-22，维护者复测修复版 `5b33591e`，目前未发现问题。提交前核对本机与仓库的 1.7 DLL、构建记录和四语资源共 6 个文件，哈希一致。[异常恢复与名称显示回归](../../../../Tests/UterusDevelopmentNative/README.md#ssc-beauty-pod-rollback)另记。外部回调、完整旧档和改色模组组合未逐项登记实机结果。

2026-12-22，维护者反馈本机测试目前未发现问题。RimWorld 1.7.5041 rev1065 开发候选 `2e58aa26` 已接入[魅力特质塑造](../../../Design/Archive/淫堕转化舱后续研究与改造.md#ssc-pod-charm)。选择窗按原版特性标签排列，沿用转化舱字号，详情正文和模组来源使用小号字体。提交前核对 16 个改动的运行文件，本机与仓库一致。

本次记录常规实机反馈，未逐项登记分辨率、改色模组及完整旧档组合。[自动回归和旧疗程片段回放](../../../../Tests/UterusDevelopmentNative/README.md#ssc-beauty-pod)按候选版本另记。

<a id="ssc-pod-occupancy-runtime"></a>

## 转化舱 · 入舱与开发目标复核实机反馈

2026-12-21，维护者反馈本机测试目前未发现问题。RimWorld 1.7.5041 rev1065 开发候选 `0d4cf968` 在写入开发进度前复核原器官，并按[实际进出舱](../../../Design/Archive/淫堕转化舱后续研究与改造.md#ssc-pod-future)使旧报价、设备编辑和人物图失效。本机已同步 1.7 DLL 和构建信息，回读哈希与候选一致。

本次为常规实机反馈，[复测场景](淫堕转化舱扩展实施与验收.md#ssc-pod-occupancy)未逐项登记结果。[原生回归与旧疗程回放](../../../../Tests/UterusDevelopmentNative/README.md#ssc-pod-occupancy)单独记录，未执行整仓发布门禁。

<a id="ssc-pod-recovery-runtime"></a>

## 转化舱 · 转化后效控制实机反馈

2026-12-21，维护者反馈本机测试目前未发现问题。RimWorld 1.7.5041 rev1065 开发候选 `2aca3c23` 已接入[转化后效控制](../../../Design/Archive/淫堕转化舱后续研究与改造.md#ssc-pod-recovery)。本机已备份并同步 7 份运行文件，回读与候选一致。

本次为常规实机反馈，[复测场景](淫堕转化舱扩展实施与验收.md#ssc-pod-recovery)未逐项登记结果。[原生回归及跨版本存档片段验证](../../../../Tests/UterusDevelopmentNative/README.md#ssc-pod-recovery)单独记录，未执行整仓发布门禁。

<a id="ssc-pod-mind-runtime"></a>

## 转化舱 · 心智重塑实机反馈

2026-12-21，维护者反馈本机测试目前未发现问题。RimWorld 1.7.5041 rev1065 开发候选 `e57041d1` 包含[心智重塑研究、特化诱导及文化重塑](../../../Design/Archive/淫堕转化舱后续研究与改造.md#ssc-pod-mind)。本机已备份并同步 20 份运行文件，回读与候选一致。

本次为两批合并候选的常规实机反馈。[复测场景](淫堕转化舱扩展实施与验收.md#ssc-pod-mind-first)未逐项登记结果。[原生回归与旧疗程回放](../../../../Tests/UterusDevelopmentNative/README.md#ssc-pod-mind-second)单独记录，未执行整仓发布门禁。

<a id="ssc-pod-body-runtime"></a>

## 转化舱 · 躯体重塑实机反馈

2026-12-21，维护者反馈本机测试目前未发现问题。测试使用 RimWorld 1.7.5041 rev1065 的开发候选 `4265ffb9`（DLL `30aab465`），包含[躯体重塑](../../../Design/Archive/淫堕转化舱后续研究与改造.md#ssc-pod-body)两批功能及逐部位结算重构。本机已备份并同步 17 份运行文件。

本次记录为合并候选的常规实机反馈。[两批复测场景](淫堕转化舱扩展实施与验收.md#ssc-pod-body-second)未逐项确认。[自动回归及旧疗程片段兼容核对](../../../../Tests/UterusDevelopmentNative/README.md#ssc-pod-body-workers)单独记录，未执行整仓发布门禁。

## 研究与加工

1. `1e6b4b57` 新增[中世纪研究](../../../../1.7/Defs/ResearchDefs/SSC_CorruptionCrystal.xml)与[艺创台订单](../../../../1.7/Defs/RecipeDefs/SSC_CorruptionCrystal.xml)。前置为 `SSC_RES_BodyPartTraining`，研究消耗 800 点。艺术工作每批将两份堕落凝胶加工成一份堕落结晶。
2. `3488c851` 加入堆叠贴图，`d7caddd4` 将[结晶基础市值](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystal.xml)定为 325。自产、交易与奖励使用相同物品。
3. 2026-12-10，RimWorld 1.7.5028 rev893 隔离宿主检查定义与引用、研究前后可用性、艺创台接单及原料不足、分叠和单叠选料。同步后维护者确认加工功能正常。[第 1 步原记录](../../../Design/Archive/堕落结晶与跨时代应用设计草案.md#开发步骤与验收重点)

## 两种用途

| 用途 | 关键规则 | 验收记录 |
| --- | --- | --- |
| 堕落结晶项链 | 一份结晶和五份金属。锻造品质、材质着色、HAR 白名单、穿戴状态与 +2 心情，复制身体时过滤穿戴状态。 | [制作、穿戴与心情](堕落结晶项链实施与实机验收.md) |
| 堕落结晶雕饰 | 三份结晶和五十份建材。实际冥想时检查 3.9 格覆盖和主人身份。多座可同时点亮，每人只挂一份设施状态。 | [建造、结算、图像、泛光与心情](结晶冥想装饰实施与实机验收.md) |

## 贸易与任务奖励

`1d3df8a4` 在[物品定义](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystal.xml)上保留双向交易 `All`，增加 `tradeTags/Artifact` 和 `thingSetMakerTags/RewardStandardLowFreq`。前者供原版贸易筛选，后者供低频奖励筛选。实际出现概率和数量由原版生成器决定。

[待验收](../../Verification/README.md#ssc-255-open-checks)分别跟踪贸易与任务发放、照灯整图读档、雕饰焦点与整图读档。

<a id="ssc-crystal-lamp-runtime"></a>

## 工业照灯的建筑、覆盖与预览

**2.5.6 最终配置。** [建筑](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystalLamp.xml)使用 40 份建材、5 钢和 1 颗结晶。与雕饰、转化舱等同列于 SexSlaveCraft 建筑分类。`8a255f1e` 将照射状态定名为「堕落辐照」，`dc71efe9` 加入 [−3 心情](../../../../1.7/Defs/HediffDefs/SSC_CorruptionCrystalLamp.xml)及四语文本。下列早期名称和用料按原候选记录。

2026-12-12，维护者在 RimWorld 1.7.5028 rev893 测试首轮建筑与覆盖，反馈未发现问题。同步候选的 DLL SHA-256 前缀为 `9b73fda4c1e7`，DLL、构建记录及 16 份 XML 均已与本机安装文件核对。测试使用原版立灯占位图。

- [堕落结晶活化](../../../../1.7/Defs/ResearchDefs/SSC_CorruptionCrystal.xml)解锁[照灯](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystalLamp.xml)。首轮用 1 颗结晶、20 钢和 30 W。普通照明与直射判定共用 `glowRadius`，半径 5.8 格。
- [地图组件](../../../../Sexslavecraft/Comps/CompSSCCrystalLamp.cs)按原版亮灯状态和视线更新覆盖。重叠时每人保留一份[结晶照射](../../../../1.7/Defs/HediffDefs/SSC_CorruptionCrystalLamp.xml)，主人免疫。每 200 tick 与雕饰[共用结算](../../../../Sexslavecraft/Hediff/HediffComp_SSCCrystalFacility.cs)，连续受照每小时平均输入 6 个百分点催眠和 1 个百分点恶堕。
- [原生宿主](../../../../Tests/UterusDevelopmentNative/README.md)通过 781／781，凝胶专项 85／85、印记专项 119／119 也分别通过。覆盖边界、墙门变化、切换来源、身份变化和重复标记清理见[照灯用例](../../../../Tests/UterusDevelopmentNative/CrystalLampTests.cs)。本次未运行整仓发布门禁。

<a id="ssc-crystal-lamp-preview"></a>

### 多灯合并预览

2026-12-12，维护者在 RimWorld 1.7.5028 rev893 实测多灯合并预览，反馈未发现问题。受测 DLL 的 SHA-256 前缀为 `9848f55f839f`。同步前已核对 16 份相关 XML，实际只更新了 DLL 和构建记录。

- [布置预览](../../../../Sexslavecraft/Comps/SSCCrystalLampPreview.cs)合并本图已建照灯、建造及安装蓝图、施工框架和鼠标虚影，包含断电和关闭的照灯。单选或多选时只合并所选照灯。边线为玫红色 `#E0529C`，不透明度 85%。
- [地图组件](../../../../Sexslavecraft/Comps/CompSSCCrystalLamp.cs)每帧汇总请求并一次绘制并集边界。预览复用实际照射的距离和遮挡判断，独立维护缓存和监听，不改变角色受照状态。
- [原生宿主](../../../../Tests/UterusDevelopmentNative/README.md)通过 782／782，凝胶专项 86／86、印记专项 119／119。自动检查覆盖选区与布置切换、规划来源增删、开关门及去重，未执行图形绘制或整仓发布门禁。

<a id="ssc-crystal-lamp-art"></a>

### 照灯建材染色与通电泛光

2026-12-12，维护者在 RimWorld 1.7.5028 rev893 实测正式贴图、建材染色及通电泛光，反馈未发现问题。受测 DLL 的 SHA-256 前缀为 `1dd47fdab66a`。

- [照灯](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystalLamp.xml)改用 40 份可选建材、5 钢和 1 颗结晶。基础美观 35，功耗 30 W。[底图](../../../../1.7/Textures/Things/Building/SSC_CorruptionCrystalLamp.png)的[建材遮罩](../../../../1.7/Textures/Things/Building/SSC_CorruptionCrystalLamp_m.png)只标记拱架和底座。
- 地图照明沿用原版 `CompGlower`。照灯读取亮灯状态，通过与冥想雕饰[共用的绘制方法](../../../../Sexslavecraft/Comps/CompProperties_SSCCrystalGlow.cs)叠加[宝石泛光](../../../../1.7/Textures/Things/Building/SSC_CorruptionCrystalLamp_Glow.png)。照灯随开关即时亮灭，雕饰保留渐变。
- 精简[照灯回归](../../../../Tests/UterusDevelopmentNative/CrystalLampTests.cs)后，隔离候选通过凝胶专项 86／86、完整原生宿主 782／782。宿主不执行图形绘制，未运行整仓发布门禁。[整图存读档](../../Verification/README.md#ssc-256-open-checks)另行核查。

<a id="ssc-crystal-collar-runtime"></a>

## 第 7 步 · 堕落结晶项圈

[制作与控制](../../../../机制详解.md#配置堕落结晶项圈)记录三个开关的默认值、注入和储备恢复。[项圈实物](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystalCollar.xml)保存三次储备，每次恢复需要 20,000 tick 有效穿戴时间。[穿戴状态](../../../../1.7/Defs/HediffDefs/SSC_CorruptionCrystalCollarEffect.xml)提供 +4 心情。

2026-12-15，维护者在 RimWorld 1.7.5028 rev893 上完成两轮实机测试，均反馈未发现问题。[设计归档](../../../Design/Archive/堕落结晶项圈设计.md) · [穿戴倍率接入规范](../../Reference/自然衰减属性与装备倍率接入规范.md#xml-接入)

- **首轮功能。** `68a5922c` 对应的隔离构建已接入极致研究、金属项圈制作、穿戴心情、三个控制开关、PNA 注入、物品图和四语文案。项圈同时接入 HAR 白名单。第 4 阶段的原生宿主通过 812/812，含凝胶与结晶专项 113/113。[PNA 专项](../../../../Tests/PnaLoad/Program.cs)当时通过 379/379。
- **穿戴效果复测。** 第二轮使用 DLL 的 SHA-256 前缀为 `9f724a437085`。两项自然衰减倍率从装备迁入[「堕落之拥」](../../../../1.7/Defs/HediffDefs/SSC_CorruptionCrystalCollarEffect.xml)。角色结算和健康栏共用[当前阶段](../../../../Sexslavecraft/Hediff/HediffStage_SSCCrystalCollar.cs)，[展示补丁](../../../../Sexslavecraft/ThePatches/Harmony_CrystalCollarDisplay.cs)仅补充主动催眠和奴性爆发许可。装备继续保存开关、注入次数和恢复进度。
- **提交前复核。** 补充代码注释后单独构建，零警告、零错误。复核 DLL 的 SHA-256 前缀为 `3dd74e144635`。完整原生宿主 812/812 通过，含 `--corruption-gel` 专项 113/113。[项圈用例](../../../../Tests/UterusDevelopmentNative/CrystalCollarTests.cs)核对四种倍率组合、制作预览和实物显示、穿戴引用失效、产胶叠加、读档后同款项圈独立切换及免疫提示。四语、镜像和 1.6 冻结检查另行执行。

两轮实机测试使用开发候选。仓库正式 DLL 和发布门禁仍按发布流程处理。

<a id="ssc-crystal-hypnosis-roles"></a>

## 主人免疫与性奴的催眠适应

2026-12-15，维护者在 RimWorld 1.7.5028 rev893 上测试主人免疫和性奴催眠适应，反馈未发现问题。实测 DLL 的 SHA-256 前缀为 `28673557f307`。[资格与三档数值](../../../Design/Archive/堕落结晶与跨时代应用设计草案.md#ssc-crystal-hypnosis-roles)

- **穿戴免疫。** [穿戴组件](../../../../Sexslavecraft/Comps/CompSSCApparelHediff.cs)按装备 XML 的 `immuneForMaster` 处理。主人仍可佩戴项链和项圈，保留装备偏移，免疫「堕落之温」「堕落之拥」及关联心情。取得主人身份时沿用共用催眠清理。退出时按实物补挂穿戴状态，已清除的催眠不会恢复。项圈仍保留开关、PNA 储量和回充进度。[开关接入](../../Reference/个人能力开关接入规范.md)
- **催眠适应。** [共用催眠](../../../../Sexslavecraft/Hediff/Hediff_SSCCorruptionGelEffect.cs)以 SSC 性奴身份和锁链或无主进度记录选择阶段。适应后催眠不再降低意识或提高全局动摇系数，按深度提供 +5%／+10%／+15% 全局工作速度。原有严重度、心情、场次记账及衰减节拍保持不变。[阶段与倍率接入](../../Reference/自然衰减属性与装备倍率接入规范.md#持续催眠与合并更新)
- **提交前复核。** 补注后隔离构建零警告、零错误，DLL 的 SHA-256 前缀为 `d3f9c513d681`。凝胶与催眠专项 113／113，完整原生宿主 812／812（含专项）。[项链](../../../../Tests/UterusDevelopmentNative/CorruptionGelThirdStepTests.cs)与[项圈](../../../../Tests/UterusDevelopmentNative/CrystalCollarTests.cs)覆盖主人穿戴、身份与人格切换、读档恢复和回充续计。[催眠档位](../../../../Tests/UterusDevelopmentNative/HypnosisWardenTests.cs)覆盖有主与无主进度、失去进度、工作速度与产胶叠加、健康详情和 Ideology 启停。四语键值、Def 和语言镜像、1.6 冻结资源检查通过。未执行整仓发布门禁。
