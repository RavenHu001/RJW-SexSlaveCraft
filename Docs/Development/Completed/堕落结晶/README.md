# 堕落结晶 · 2.5.5 实施索引

第 16.2 项在 1.7 主线完成中世纪加工、两种用途及原版供给接入。对应 PR #55。下列记录按实际验收范围拆分。[版本核对](../../../Releases/2.5.5/2.5.5开发归并核对.md) · [后续应用规划](../../../Design/堕落结晶与跨时代应用设计草案.md)

## 研究与加工

1. `1e6b4b57` 新增[中世纪研究](../../../../1.7/Defs/ResearchDefs/SSC_CorruptionCrystal.xml)与[艺创台订单](../../../../1.7/Defs/RecipeDefs/SSC_CorruptionCrystal.xml)。前置为 `SSC_RES_BodyPartTraining`，研究消耗 800 点。艺术工作每批将两份堕落凝胶加工成一份堕落结晶。
2. `3488c851` 加入堆叠贴图，`d7caddd4` 将[结晶基础市值](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystal.xml)定为 325。自产、交易与奖励使用相同物品。
3. 2026-12-10，RimWorld 1.7.5028 rev893 隔离宿主检查定义与引用、研究前后可用性、艺创台接单及原料不足、分叠和单叠选料。同步后维护者确认加工功能正常。[第 1 步原记录](../../../Design/堕落结晶与跨时代应用设计草案.md#开发步骤与验收重点)

## 两种用途

| 用途 | 关键规则 | 验收记录 |
| --- | --- | --- |
| 堕落结晶项链 | 一份结晶和五份金属。锻造品质、材质着色、HAR 白名单、穿戴状态与 +2 心情，复制身体时过滤穿戴状态。 | [制作、穿戴与心情](../堕落结晶项链实施与实机验收.md) |
| 堕落结晶雕饰 | 三份结晶和五十份建材。实际冥想时检查 3.9 格覆盖和主人身份。多座可同时点亮，每人只挂一份设施状态。 | [建造、结算、图像、泛光与心情](../结晶冥想装饰实施与实机验收.md) |

## 贸易与任务奖励

`1d3df8a4` 在[物品定义](../../../../1.7/Defs/ThingsDefs/SSC_CorruptionCrystal.xml)上保留双向交易 `All`，增加 `tradeTags/Artifact` 和 `thingSetMakerTags/RewardStandardLowFreq`。前者供原版贸易筛选，后者供低频奖励筛选。实际出现概率和数量由原版生成器决定。

[待验收](../../Verification/README.md#ssc-255-open-checks)分别跟踪贸易、任务发放与雕饰焦点、整图读档。

<a id="ssc-crystal-lamp-runtime"></a>

## 工业照灯的建筑、覆盖与预览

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

当前仍用原版立灯占位图。[正式贴图](../../../Design/堕落结晶与跨时代应用设计草案.md#ssc-crystal-lamp)待制作，[整图存读档](../../Verification/README.md#ssc-255-open-checks)另行核查。
