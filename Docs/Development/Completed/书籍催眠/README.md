# 书籍催眠完成索引

2026-12-09，RimWorld 1.7 的书籍催眠随 PR #54 合入 `main`（`8d24830c`），归入 [SSC 2.5.5 开发版](../../../Releases/2.5.5/2.5.5发布说明.md)。正式版基线见[2.5.4 发布归档](../../../Releases/2.5.4/2.5.4版本验证.md#ssc-254-release)。

淫堕之书沿用原版书籍的生成、阅读和小说娱乐倍率。书籍详情按品质显示每有效阅读小时 6%～24% 的基础施加速率，阅读与堕落凝胶经通用入口累加到同一个身体 Hediff，共用 100% 严重度上限。书名和简介由四语规则包生成，阅读展开时绘制 50% 强度的常亮紫色泛光。 [玩家规则](../../../../机制详解.md#ssc-hypnosis-book)

## 实施与验收

| 范围 | 记录 |
| --- | --- |
| 第一批通用施加入口与堕落凝胶 | [实施与实机验收](通用催眠施加入口实施与实机验收.md) |
| 第二批书种与后续美术 | [书籍实施与实机验收](书籍催眠实施与实机验收.md)汇总书种、专用贴图和泛光的原始候选及反馈。 |
| 语言资源 | [简中文案与四语维护](../../Reference/催眠书简中文案维护.md)记录定稿、书名与简介组合及实机核对。 |
| 合并前回归 | [分支复核](书籍催眠实施与实机验收.md#分支复核)记录精简后的凝胶与书籍专项 **72／72**。 [原生宿主记录](../../../../Tests/UterusDevelopmentNative/README.md) |

## 文件归属

| 用途 | 位置 |
| --- | --- |
| 通用施加、阅读与绘制 | [通用入口](../../../../Sexslavecraft/common/SSCHypnosisUtility.cs) · [凝胶摄入接入](../../../../Sexslavecraft/common/IngestionOutcomeDoer_SSCCorruptionGel.cs) · [阅读效果](../../../../Sexslavecraft/common/BookOutcomeDoer_SSCHypnosis.cs) · [展开泛光](../../../../Sexslavecraft/common/Graphic_SSCHypnosisBookOpen.cs) |
| 1.7 运行内容 | [书籍 Def](../../../../1.7/Defs/Books/SSC_HypnosisBook.xml) · [64×64 运行贴图](../../../../1.7/Textures/Things/Item/Book/SSC_HypnosisBook/) · [程序集构建记录](../../../../1.7/BUILD-INFO.json) |
| 本地化 | [1.7 运行语言](../../../../1.7/Languages/) · [源码语言镜像](../../../../Sexslavecraft/Languages/) · [键与资源路径](../../Reference/催眠书简中文案维护.md#回填定位) |
| 美术原稿 | [九张定稿原图与尺寸对照](../../../Art/SSC_HypnosisBook/Final/) · [原始提示词](../../../Art/Source/SSC_HypnosisBook.v9.prompt.txt) |
| 测试 | [书籍原生用例](../../../../Tests/UterusDevelopmentNative/HypnosisBookTests.cs) · [凝胶与共用入口用例](../../../../Tests/UterusDevelopmentNative/CorruptionGelThirdStepTests.cs) |
| 已交付设计与后续 | [首批归档设计](../../../Design/Archive/书籍催眠首批开发规划.md) · [第 5 项后续来源](../../../Design/未来内容开发规划.md#后续来源与待设计事项) |
