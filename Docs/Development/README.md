# 开发资料入口

当前正式基线为 **SSC 2.5.7**，面向 RimWorld 1.7。1.6／Common 保留 SSC 2.4.1 冻结基线。[正式发布归档](../Releases/2.5.7/2.5.7版本验证.md#ssc-257-release)

[文档总索引](../README.md) · [2.5.7 版本说明](../Releases/2.5.7/2.5.7发布说明.md) · [开发日志](开发更新记录.md)

从[接手顺序](#ssc-257-reading-order)进入各主题。

2.5.7 发布后，[PNA 武器前三批重构与鼠族绘制兼容](Completed/PNA武器重构与鼠族绘制兼容验收.md)已在 1.7 开发版验收。

## 按任务选择资料

| 任务 | 入口与阅读顺序 |
| --- | --- |
| 维护现有功能 | [完成索引](Completed/README.md#ssc-257-completed) → 主题完成核对 → 实施／验收记录 → [已交付设计](../Design/Archive/README.md) |
| 设计后续开发 | [未来开发清单](../Design/README.md#当前专项规划) → 对应专项方案 → [需求编号与开发沿革](../Design/未来内容开发规划.md) |
| 继续明确的实机核查 | [待验收](Verification/README.md#当前专项) → 对应候选与已确认范围 → 本次验证步骤 |
| 接入能力或公共规则 | [现行开发规范](Reference/README.md) → 原载体与上下文契约 → 相关源码与必要回归 |
| 绘制或修改 SVG 贴图 | [通用指导方针](Reference/矢量贴图绘制指南/README.md) → 按对象读[建筑](Reference/矢量贴图绘制指南/建筑.md)或[武器与弹体](Reference/矢量贴图绘制指南/武器与弹体.md) → [分层图例与源稿](../Art/SVG贴图绘制经验/README.md) |
| 追溯实现与文档沿革 | [开发日志](开发更新记录.md) → [代码复盘](Reviews/README.md)／[历史交接](Reference/History/README.md)；旧入口摘录见[索引沿革](Reference/History/索引沿革/README.md) |

## 开发前先查可复用接口

先读仓库[开发协作约定](../../AGENTS.md)和[现行开发规范与历史参考](Reference/README.md)。新增同类个人布尔能力，优先按[个人能力开关接入规范](Reference/个人能力开关接入规范.md)复用已有注册、原载体后端、状态查询、UI 行与上下文提交；框架三批已完成，归档的是实施规划和验收依据，接入规范继续用于后续开发。

1.7 调教管理窗口复用能力查询、提交和各功能的保存入口。概况与「身体与外观」共用窗口内的能力行，现行接入与放置规则见[个人能力开关规范](Reference/个人能力开关接入规范.md)。

<a id="ssc-257-reading-order"></a>

## 2.5.7 正式版接手顺序

1. 读[玩法变化](../Releases/2.5.7/2.5.7发布说明.md#中文)，按[归并清单](../Releases/2.5.7/2.5.7开发归并核对.md)定位 2.5.6 标签之后的提交与文件。
2. 在[完成索引](Completed/README.md#ssc-257-completed)查欲兽与负重、转化舱、孕母、奴性爆发及 PNA 美术。查看[分批验证](../Releases/2.5.7/2.5.7版本验证.md)时先确认 DLL 摘要和实测范围。
3. 兼容复测从[待验收](Verification/README.md#ssc-257-open-checks)选取。独立动物指挥模组、特化重构和转化舱远期设想见[规划](../Design/README.md#当前专项规划)。

<a id="ssc-256-reading-order"></a>

## 2.5.6 正式版接手顺序

1. 从[双语说明](../Releases/2.5.6/2.5.6发布说明.md)和[归并清单](../Releases/2.5.6/2.5.6开发归并核对.md)区分 2.5.5 的结晶前四步与 2.5.6 的第 5～7 步及囚犯扩展。
2. [新手引导专题](Completed/新手引导/README.md)收录四语研究和任务文案的核对依据。[完成索引](Completed/README.md#ssc-256-completed)按主题指向照灯、转化舱、项圈、催眠适应和在押状态。维护装备时先核对[保存归属](Reference/个人能力开关接入规范.md)和[持续催眠](Reference/自然衰减属性与装备倍率接入规范.md#持续催眠与合并更新)。
3. 查[分批验证](../Releases/2.5.6/2.5.6版本验证.md)区分仓库 DLL 与 PR #57 实测候选。复测从[独立核查](Verification/README.md#ssc-256-open-checks)进入。后续开发版的转化舱扩展见[实施与验收](Completed/堕落结晶/淫堕转化舱扩展实施与验收.md)。

<a id="ssc-255-reading-order"></a>

## 2.5.5 开发版接手顺序

1. 先看[开发说明](../Releases/2.5.5/2.5.5发布说明.md)和[归并范围](../Releases/2.5.5/2.5.5开发归并核对.md)，确认两个合并批次与此前平衡调整。
2. 按[完成索引](Completed/README.md#ssc-255-completed)查书籍、结晶、衰减、转奴与无主修复。新增衰减来源先读[自然衰减与装备倍率规范](Reference/自然衰减属性与装备倍率接入规范.md)。
3. [版本验证](../Releases/2.5.5/2.5.5版本验证.md)区分仓库 DLL 和本机实测候选。实际贸易、奖励、焦点及整图读档查[独立核查](Verification/README.md#ssc-255-open-checks)。后续两批见[2.5.6 接手顺序](#ssc-256-reading-order)。待开发内容查[当前规划](../Design/README.md#当前专项规划)。

<a id="ssc-254-reading-order"></a>

## 2.5.4 正式版接手顺序

1. 读[双语版本说明](../Releases/2.5.4/2.5.4发布说明.md)，确认本期功能范围。
2. 从[完成索引](Completed/README.md#ssc-254-completed)进入调教 RJW 适配、共用催眠、恶堕场末结算及零阶指派，先看实施与验收，再查归档设计。
3. 查[版本验证](../Releases/2.5.4/2.5.4版本验证.md)和[开发归并](../Releases/2.5.4/2.5.4开发归并核对.md)，核对各批受测候选、主线截止点及正式发布结果。
4. 新需求查[当前规划](../Design/README.md#当前专项规划)，独立复测查[待验收](Verification/README.md#当前专项)。

<a id="ssc-253-reading-order"></a>

## 2.5.3 正式版接手顺序

1. 读[双语版本说明](../Releases/2.5.3/2.5.3发布说明.md)，确认无主性奴、绑定与解绑的正式规则，以及一并交付的 2.5.2 范围。
2. 从[2.5.3 完成索引](Completed/README.md#ssc-253-completed)进入[无主性奴主题索引](Completed/无主性奴/README.md)，按需查五批实现、凝胶往返、市值、文化及倒地修复；恶堕解耦、爆发初版与文化结算见[2.5.2 完成索引](Completed/README.md#ssc-252-completed)。
3. 查[版本验证](../Releases/2.5.3/2.5.3版本验证.md)，区分分批实机、合并前整仓回归和正式构建／安装包门禁。提交边界见[开发归并](../Releases/2.5.3/2.5.3开发归并核对.md)。
4. 后续实现从[当前规划](../Design/README.md#当前专项规划)进入，明确待确认的显示与兼容场景从[待验收](Verification/README.md#当前专项)进入。

## 已完成、待验收与后续规划

已关闭的实施与故障验收在 Completed；已交付设计在 Design/Archive；现行接入规范继续留 Reference。Verification 只跟踪已实现且尚未关闭的具体范围，Design 保留未实现、待设计或暂缓的需求。

历史提示词与交接保持原日期及适用范围，沿革中的“待发布”“待实机”和旧测试计数按原批次阅读。较早版本的阅读顺序与分批更新已移至[开发入口历史摘录](Reference/History/索引沿革/开发入口历史摘录.md)，现行版本范围统一从[版本索引](../Releases/README.md)进入。
