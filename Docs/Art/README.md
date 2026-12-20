# 美术资源与提示词索引

绘制 SVG 贴图从[通用指导方针](../Development/Reference/矢量贴图绘制指南/README.md)开始。武器与投射物另见[武器与弹体专项](../Development/Reference/矢量贴图绘制指南/武器与弹体.md)，分层和缩放实例见[绘制图解](SVG贴图绘制经验/README.md)。

**2.4.10 开发美术**包括兔「精心料理」、狐「应急包扎」的专用图标，以及 v2.4.9 发布后更新的三档发烟器贴图。图标的本机验收见[兔第二批](../Development/Completed/宠物特化/兔特化家政第二批实机验收.md)及[狐第二批](../Development/Completed/宠物特化/狐狸特化第二批实机验收.md)，三档贴图更新见[归并核对](../Releases/2.4.10/2.4.10开发归并核对.md)。

**2.4.9 美术交付**包括堕落凝胶物品图、三档催情发烟器贴图与受孕花苞图标。下表提供实际资源与接入记录的入口。

2.4.8登记包含孕母普通／终极标签配色的已验收修订，实际阶段和四语名称以当前资源为准；技能暂沿用既有图标，不声明新增专用图稿。详见[最终校对](../Development/Completed/孕母特化最终校对.md)及[2.4.8范围](../Releases/2.4.8/2.4.8发布说明.md)。

2.4.7开发登记沿用现有美术，本轮无新增美术交付；下方2.4.6及更早资源的引入／验收日期保持原样。当前版本范围见[2.4.7说明](../Releases/2.4.7/2.4.7发布说明.md)。

2026-10-24 分类整理：旧刺击特效的[最终生成提示词](Source/SSC_PnaStabSpindle.prompt.txt)从 Verification/Assets 移入美术 Source。该特效已被后续泛光实现取代，提示词仅保存历史来源，不重新接入运行资源。

2.4.6 的美术交付包括以下资源。[猫狗技能图标](宠物特化技能图标.md)原属2.4.5里程碑、已整合至2.4.6，[战斗超频图标](战斗超频图标.md)也已交付。以下三代武器资源归属 **2.4.3**：三代九武器的专用美术和对应反馈已交付。先读[太空完成核对](../Development/Completed/SSC太空时代纳米催情液武器完成核对.md)确认最终状态；两枪保留已认可的原版声音，两代鞭子后续音效暂缓。原稿、导出和验收日期保留。

[文档总索引](../README.md) · [开发日志](../Development/开发更新记录.md)

两把工业气枪当前采用已认可的短鞭画风重描边版，源图为各自目录的 `*_WhipStyleHeavy.png`，256×256透明画布；drawSize=速射1.05／精确1.25。维护者已认可游戏效果并授权提交，见[速射针枪验收](../Development/Completed/SSC速射针枪短鞭画风贴图接入与测试.md)和[精确针枪验收](../Development/Completed/SSC精确针枪短鞭画风重描边贴图接入与测试.md)。旧Approved／Redraw与非重描边WhipStyle保留作阶段来源。

工业三武器当前 8 张运行 PNG、短鞭姿态／残影和两枪原版气流声音均已完成并获分批认可，统一见[工业完成核对](../Development/Completed/SSC工业时代纳米催情液武器完成核对.md)；旧图、旧 drawSize 与“尚未开始”属于阶段记录。

此目录保存生成提示词、资源说明与版本备份；当前运行纹理位于 `1.7/Textures/`（版本覆盖）与 `Common/Textures/`（共享冻结基线），当前选定版本以开发日志中的最新决定为准。

| 文档或资源 | 用途与状态 |
| --- | --- |
| [堕落结晶项圈 SVG 原稿](Source/SSC_CorruptionCrystalCollar.svg) | 方案 B，颈前穿孔活动环。使用 Node.js 和 sharp 运行[导出脚本](Source/Export-CrystalCollar.cjs)，从同一原稿生成 256×256 [主图与材质遮罩](../../1.7/Textures/Things/Item/SSC_CorruptionCrystalCollar/)。[项圈实机验收](../Development/Completed/堕落结晶/README.md#ssc-crystal-collar-runtime)已完成。 |
| [淫堕转化舱贴图方案](淫堕转化舱贴图方案.md) | [空舱定稿与实测](../Development/Completed/堕落结晶/淫堕转化舱首批实施与验收.md#ssc-pod-empty-art) · [原图](Source/SSC_ConversionPod_Empty_Source.png) · [无液面前玻璃](Source/SSC_ConversionPod_ChamberGlass.svg) · [洗脑眼罩与私处遮片](淫堕转化舱贴图方案.md#ssc-pod-art-guides) · [三轮实机核对](淫堕转化舱贴图方案.md#ssc-pod-art-checks) |
| [结晶冥想装饰定稿原图](Source/SSC_CorruptionCrystalMeditationDecoration_Dark_Source.png) | 三颗宝石整体压暗版，1254×1254 透明原图。256×256 运行图与建材染色遮罩见[实机记录](../Development/Completed/堕落结晶/结晶冥想装饰实施与实机验收.md#专用贴图实机验收)。[加粗黑边阶段原图](Source/SSC_CorruptionCrystalMeditationDecoration_Source.png)保留供追溯。 |
| [催眠书定稿原图](SSC_HypnosisBook/Final/) | 合书、四向展开和四向书柜竖放共九张透明原图。64×64 纯黑描边版已通过实机验收并合入 1.7 主线。 [尺寸对照](SSC_HypnosisBook/Final/comparison-32-64.png) · [原始提示词](Source/SSC_HypnosisBook.v9.prompt.txt) · [运行贴图](../../1.7/Textures/Things/Item/Book/SSC_HypnosisBook/) · [验收记录](../Development/Completed/书籍催眠/书籍催眠实施与实机验收.md#专用贴图实机验收) |
| [堕落凝胶专用物品图](../../1.7/Textures/Things/Item/SSC_CorruptionGel.png) | 重黑边 256×256 透明图。选定稿和显示验收见[完成记录](../Development/Completed/堕落凝胶/堕落凝胶四步开发完成核对.md#贴图与文案实机验收2026-11-02)。 |
| [三档催情发烟器专用贴图](../Development/Completed/催情发烟器/中世纪与工业发烟器实现与验证.md#三档专用美术实机验收关闭) | 香薰炉、工业雾化器和太空发烟器的最终专用图与实机反馈。 |
| [受孕花苞图标](../../1.7/Textures/UI/Icons/Abilities/SSC_FertilityConception.png) | 128×128 透明技能图标。选稿、导入及显示结果见[接入与验收](../Development/Completed/受孕技能花苞图标接入与验收.md)。 |
| [精心料理图标](../../1.7/Textures/UI/Icons/Abilities/SSC_PetRabbitCarefulCooking.png) | 长耳兔与平底锅，128×128 透明技能图标，已获实机显示认可。 [接入与验收](../Development/Completed/宠物特化/兔特化家政第二批实机验收.md#专用图标显示验收) |
| [应急包扎图标](../../1.7/Textures/UI/Icons/Abilities/SSC_PetFoxEmergencyTend.png) | 橙红狐首与医用绷带卷，128×128 透明技能图标，随第二批通过实机验收。 [验收](../Development/Completed/宠物特化/狐狸特化第二批实机验收.md) · [生成提示词](Source/SSC_PetFoxEmergencyTend.prompt.txt) |
| [宠物特化技能图标](宠物特化技能图标.md) | 驯兽的垂耳犬与手掌、贴心安抚的闭眼猫脸与爱心；原稿、128px 透明导出、提示词及本机同步记录，狗图标放大后两图均获实机认可并授权提交 |
| [太空脉冲枪选图与接入](SSC_PnaPulseGun/README.md) | 当前明确选定exec-511d72eb单槽分层重描边暗色版；256px、drawSize=1.05，已同步本机，本轮效果已获认可，授权提交；此前验收保留历史 |
| [太空投射枪选图与接入](SSC_PnaProjectorGun/README.md) | 当前明确选定exec-c42a1a6e长条光学舱重描边v4；256px、drawSize=1.25，原稿已认可，已同步本机，本轮效果已获认可，授权提交 |
| [太空丝鞭三姿态](SSC_PnaSilkWhip/Poses.md) | 待机v3、挥击v2与回落原稿已提交423a883；256px柄长约64px，共同柄心，手持1.75、复用工业姿态／残影，三姿态与尺寸调整已获实机认可并授权提交 |
| [太空丝鞭关机物品图](SSC_PnaSilkWhip/README.md) | 当前v2加重黑边、256×256透明图、drawSize=0.75；已获维护者实机认可并授权提交；v1提交历史保留 |
| [SVG 贴图绘制经验](SVG贴图绘制经验/README.md) | 用项圈、反曲弓和吹箭筒拆解遮挡顺序，附试稿对照、可运行的套筒示例、游戏尺寸预览和导出方法。 |
| [RimWorld 武器贴图绘制与导入经验](RimWorld武器贴图绘制与导入经验.md) | 小尺寸辨识、描边、构型／护木、材质、参考图、多姿态、投射物和透明导出；区分项目实测参数与通用原则 |
| [PNA 武器与弹丸资源](SSC纳米催情液武器资源.md) | 中世纪短矛、吹箭筒、反曲弓和两种弹体的 SVG 原稿、[导出脚本](Source/Export-PnaMedieval.cjs)与运行 PNG，以及三代武器的声音和特效 |
| [短鞭多姿态原稿选定记录](SSC短鞭多姿态原稿选定记录.md) | 物品、待机、抽击、回落四张原稿及 256×256 对齐导出图；柄长约 80 px、统一柄部锚点，多姿态、待机 45°与触发修正已接入并实机验收 |
| [战斗超频专属图标](战斗超频图标.md) | 1.7 项圈与紫色战刃版，128px 透明导出、原稿／提示词和单图同步记录，显示及大小已获实机认可并授权提交；Common 旧图与历史验收保留 |
| [欲望之种首版提示词](欲望之种贴图提示词.txt) | 原始首版生成记录；2026-10-12 维护者决定恢复该版 |
| [欲望之种平面化提示词](欲望之种贴图平面化提示词.txt) | 历史画风尝试，保留追溯；当前使用恢复后的首版 |
| [欲望之种首版备份](SSC_DesireSeed_v1.png) | 原始首版图像备份 |
| [游戏使用的欲望之种贴图](../../Common/Textures/Things/Item/SSC_DesireSeed.png) | 运行资源；对应恢复记录见开发日志 |
