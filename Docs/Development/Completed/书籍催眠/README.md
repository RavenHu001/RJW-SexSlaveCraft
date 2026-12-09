# 书籍催眠实施与实机验收

2026-12-09，1.7 开发分支交付通用催眠施加入口、淫堕之书、四语随机文库、64×64 专用贴图和 50% 常亮紫色泛光。书籍沿用原版小说的品质娱乐倍率，详情显示每有效阅读小时的催眠施加百分比。 [通用施加入口验收](通用催眠施加入口实施与实机验收.md) · [四语文案维护](../../Reference/催眠书简中文案维护.md) · [美术定稿](../../../Art/SSC_HypnosisBook/Final/) · [归档设计](../../../Design/Archive/书籍催眠首批开发规划.md)

## 第二批初次实施

2026-12-08，维护者确认第二批同步候选「实机测试没问题」。独立催眠书种在 `codex/book-hypnosis` 开发分支完成验收，候选基于 `228c08c0` 及第二批工作树改动。 [书籍催眠设计](../../../Design/Archive/书籍催眠首批开发规划.md) · [第一批通用施加入口验收](通用催眠施加入口实施与实机验收.md)

- `SSC_HypnosisBook` 继承原版 `BookBase`，沿用原版品质生成、书籍池、书柜、手动与自主阅读。第二批候选使用原版小说图像与 `Test Book`、`Placeholder description` 等占位文字。 [书籍 Def](../../../../1.7/Defs/Books/SSC_HypnosisBook.xml)
- 原版阅读回调按实际有效读量向通用催眠入口提交增量。七档品质每有效阅读小时施加 `0.06` 至 `0.24` 严重度，原版书籍详情读取同一速率。阅读和堕落凝胶作用于同一个身体 Hediff，总严重度按既有规则封顶为 `1.00`。 [阅读效果](../../../../Sexslavecraft/common/BookOutcomeDoer_SSCHypnosis.cs) · [共用施加入口](../../../../Sexslavecraft/common/SSCHypnosisUtility.cs)

## 隔离构建与自动回归

RimWorld **1.7.5028 rev893**、SDK **10.0.402**。生产候选和原生宿主隔离构建均为零警告、零错误。`UterusDevelopmentNative --corruption-gel` **72／72**，同一候选的原生宿主完整范围 **767／767**，既有 Def 镜像 **50／50**。新增 1 项 Core 用例，以实际 XML、Core `BookBase` 和原版书籍生成与阅读入口，核对普通和传奇品质的显示及剂量，以及书籍和凝胶共用 Hediff 封顶。宿主隔离图形与随机作者生成。候选产物和日志位于 `.builds/book-hypnosis-batch2/`。 [原生书籍回归](../../../../Tests/UterusDevelopmentNative/HypnosisBookTests.cs) · [原生宿主记录](../../../../Tests/UterusDevelopmentNative/README.md)

## 同步与实机验收

2026-12-08 22:18（美东时间），将第二批 DLL、书籍 Def 和构建记录同步到本机 SSC 的 1.7 目录。第一批 DLL 和构建记录已备份，三个同步文件的 SHA-256 均已核对。隔离构建、原生回归及本机安装的 DLL 哈希均为 `9c2f384a702e3772651fe1d93fcbe550a74cadc85cc0e00996f52b076afa81a6`。同步回执和备份位于 `.builds/book-hypnosis-batch2/local-deployment-20261209-031747-115-UTC/`。

同日 22:29，本机以 RimWorld 1.7.5028 rev893 启动新的游戏会话。实机验收依据为维护者对同步候选的整体反馈，具体自动核查见上节。

## 专用贴图实机验收

2026-12-09，维护者确认催眠书专用贴图实机测试无问题。合书和物品图标共用一张贴图，阅读展开和书柜竖放各有四向贴图。展开与竖放的西向均由各自东向水平镜像。九张 1254×1254 定稿原图与 32／64 px 对照保存在同一目录。 [定稿原图](../../../Art/SSC_HypnosisBook/Final/) · [缩小对照](../../../Art/SSC_HypnosisBook/Final/comparison-32-64.png)

本机 1.7.5028 rev893 的实机验收使用了九张 64×64 RGBA PNG。同步时核对了这九张贴图及书籍 Def 共十个文件的 SHA-256，Def 镜像与版本布局检查通过。 [书籍 Def](../../../../1.7/Defs/Books/SSC_HypnosisBook.xml)

同日从定稿原图导出九张 128×128 RGBA PNG 供实机对比。维护者反馈 64×64 版显示效果更好，因此从备份恢复仓库及本机的九张 64×64 运行贴图。恢复后的文件与首次通过实机验收的文件 SHA-256 全部一致。 [当前运行贴图](../../../../1.7/Textures/Things/Item/Book/SSC_HypnosisBook/)

随后将九张原图和对应的 64×64 运行贴图的描边主体从 `RGB(41, 29, 35)` 修正为纯黑 `#000000`，保留透明通道和边缘过渡。2026-12-09，维护者确认纯黑描边版实机测试通过，确定该版为最终运行贴图。九张同步文件的 SHA-256 已核对。 [定稿原图与尺寸对照](../../../Art/SSC_HypnosisBook/Final/) · [运行贴图](../../../../1.7/Textures/Things/Item/Book/SSC_HypnosisBook/)

## 紫色泛光实机验收

2026-12-09，维护者确认 50% 强度版实机效果合适。催眠书展开时在 `MoteOverhead` 层叠画一层常亮紫光，覆盖约 1.40 × 1.24 格。光晕沿用原版书本位置、朝向和开合时机，复用 `BrightFlash` 纹理并缓存一份网格和材质。 [泛光绘制](../../../../Sexslavecraft/common/Graphic_SSCHypnosisBookOpen.cs) · [展开图配置](../../../../1.7/Defs/Books/SSC_HypnosisBook.xml)

RimWorld 1.7.5028 rev893 的隔离构建通过，凝胶与书籍回归 72／72 通过。原生绘制探针确认合书只提交原版绘制，四个朝向展开时各多提交一层 50% 强度的头顶泛光。实机候选 DLL 的 SHA-256 为 `996fe4706aa605b19b3f54e2df7608d2bdcf19b3e73508afaf8b8b011789a0ad`。提交前已复核游戏安装件和书籍 Def。

## 分支复核

2026-12-09，复查通用催眠入口、原版阅读结算、四语文库和泛光。既有书籍回归补查普通品质的原版小说娱乐倍率和展开图类型。复核候选隔离构建通过，凝胶与书籍回归 72／72，通过四向泛光绘制、四语格式、资源镜像和文档链接检查。 [书籍回归](../../../../Tests/UterusDevelopmentNative/HypnosisBookTests.cs)

同日精简自动回归，书籍用例复用同一本书验证两档品质、实际阅读结算及与凝胶叠加；由通用施加入口用例验证同一 Hediff 的严重度封顶。使用仓库 DLL 复跑凝胶与书籍专项，72／72 通过。 [本轮测试记录](../../../../Tests/UterusDevelopmentNative/README.md)

## 仓库运行产物

2026-12-09，使用当前分支源码重建仓库 1.7 DLL 和构建记录。仓库 DLL 的 SHA-256 为 `d5e3a4d4704737bebc64b22f1cbaa28748954924632fc09250e68709eeaa5fd7`，以该 DLL 运行的凝胶与书籍回归 72／72 通过，绘制探针核对了四向开书和合书状态。上文实机反馈对应此前同步给维护者的候选。 [仓库构建记录](../../../../1.7/BUILD-INFO.json) · [1.7 构建入口](../../../../Scripts/Build-Mod.ps1)
