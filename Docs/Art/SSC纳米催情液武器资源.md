# SSC 纳米催情液武器资源

首批资源归属 **2.4.3（仅 1.7）**：三代九武器的专用美术和对应反馈已交付。先读[太空完成核对](../Development/Completed/SSC太空时代纳米催情液武器完成核对.md)确认最终状态；两枪保留已认可的原版声音，两代鞭子后续音效暂缓。原稿、导出和验收日期保留。

首批资源核对：2026-10-20，仅用于 1.7 开发分支；1.6／Common 基线不变。所有下表 PNG 均为真实透明 RGBA。原始图、生成提示词、导出脚本与阶段备份的具体记录见对应实现文档，不将本机 `.builds/` 临时文件视为发布资源。

[工业完成核对](../Development/Completed/SSC工业时代纳米催情液武器完成核对.md) · [首批完成核对](../Development/Completed/SSC武器拓展首批完成核对.md) · [美术索引](README.md)

| 资源 | 画布与方向 | 游戏参数 | 说明 |
| --- | --- | --- | --- |
| [太空脉冲枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaPulseGun.png) | 256×256，水平朝右 | drawSize=1.05 | [第二稿配 B 斜窗](Source/SSC_PnaPulseGun.svg)，短枪口和单紫槽 |
| [太空投射枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaProjectorGun.png) | 256×256，水平朝右 | drawSize=1.25 | [第一稿配 B 斜窗](Source/SSC_PnaProjectorGun.svg)，长条光学舱和单紫槽 |
| [太空丝鞭关机物品图](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip.png) | 256×256，水平朝右 | drawSize=0.75 | [第一稿](Source/SSC_PnaSilkWhip.svg)，只显示握柄 |
| [太空丝鞭待机](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip_Idle.png) | 256×256，柄长 64 px | 手持 1.75，待机 45° | [B 分丝 · 姿态 1](Source/SSC_PnaSilkWhip_Idle.svg)，长垂 |
| [太空丝鞭挥击](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip_Attack.png) | 256×256，柄长 64 px | 手持 1.75，挥击 6 tick | [B 分丝 · 姿态 3](Source/SSC_PnaSilkWhip_Attack.svg)，越顶下击 |
| [太空丝鞭回落](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip_Recovery.png) | 256×256，柄长 64 px | 手持 1.75，回落 12 tick | [B 分丝 · 姿态 2](Source/SSC_PnaSilkWhip_Recovery.svg)，波形回弹 |
| [工业精确针枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaNeedleRifle.png) | 256×256，水平朝右 | drawSize=1.25 | [第二稿](Source/SSC_PnaNeedleRifle.svg)，枪机侧窗只露出紫色针弹管中段 |
| [工业速射针](../../1.7/Textures/Things/Projectile/SSC_PnaRepeaterNeedle.png) | 128×128，针尖朝上 | drawSize=0.4 | [第一稿](Source/SSC_PnaRepeaterNeedle.svg)，短药管与紧凑尾翼 |
| [工业精确针](../../1.7/Textures/Things/Projectile/SSC_PnaRifleNeedle.png) | 128×128，针尖朝上 | drawSize=0.4 | [第一稿](Source/SSC_PnaRifleNeedle.svg)，长药管、后掠尾翼，沿用独立飞行尾迹 |
| [工业速射针枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaNeedleRepeater.png) | 256×256，水平朝右 | drawSize=1.05 | [第二稿](Source/SSC_PnaNeedleRepeater.svg)，一体式枪托内嵌气罐，弹匣有四段视窗 |
| [工业短鞭](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip.png) | 256×256，握柄在左 | drawSize=1.4 | [物品图第二稿](Source/SSC_PnaShortWhip.svg)，三股鞭束自然展开 |
| [短鞭待机](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip_Idle.png) | 256×256，握柄在左 | drawSize=1.4 | [第三稿](Source/SSC_PnaShortWhip_Idle.svg)，运行时绕柄心旋转，柄尾向下斜 45°，鞭梢自然垂落 |
| [短鞭挥击](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip_Attack.png) | 256×256，握柄在左 | drawSize=1.4 | [第二稿](Source/SSC_PnaShortWhip_Attack.svg)，实际出手播放 6 tick，包括打空 |
| [短鞭回落](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip_Recovery.png) | 256×256，握柄在左 | drawSize=1.4 | [第二稿](Source/SSC_PnaShortWhip_Recovery.svg)，回落 12 tick 后恢复待机，残影共用时钟 |
| [短矛](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortSpear.png) | 256×256，水平朝右 | drawSize=1，无额外装备角度 | [第十二稿](Source/SSC_PnaShortSpear.svg)，直木杆、金属尾套和紫色叶形阔刃。刃根位于 x=183，沿用命中泛光范围 |
| [吹箭筒](../../1.7/Textures/Things/Item/Equipment/SSC_PnaBlowpipe.png) | 256×256，水平朝右 | drawSize=1，角度 0 | [第十三稿](Source/SSC_PnaBlowpipe.svg)，左侧木吹口，右侧金属管口，筒下固定一支备箭 |
| [反曲弓](../../1.7/Textures/Things/Item/Equipment/SSC_PnaRecurveBow.png) | 256×256，弦在左，朝右 | drawSize=1，角度 0 | [第十稿](Source/SSC_PnaRecurveBow.svg)，空弦、紫色握把。装备与发射均使用原版 `Bow_Recurve` |
| [吹箭投射物](../../1.7/Textures/Things/Projectile/SSC_PnaDart.png) | 128×128，箭头朝上 | drawSize=0.5 | [第十四稿](Source/SSC_PnaDart.svg)，叶形箭尖、木杆和米色纤维尾塞 |
| [反曲弓箭矢](../../1.7/Textures/Things/Projectile/SSC_PnaBolt.png) | 128×128，箭头朝上 | drawSize=0.6 | [第十四稿](Source/SSC_PnaBolt.svg)，棱形箭尖、细木杆、灰色尾羽和弦槽 |

2026-12-20 更新了中世纪三件武器和两种弹体。维护者实机测试后反馈未发现问题，见[本批记录](../Development/开发更新记录.md#2026-12-20-中世纪-pna-武器与弹体重绘)。武器保留粗黑轮廓，弹体不加粗黑边。用安装了 sharp 的 Node.js 运行 [导出脚本](Source/Export-PnaMedieval.cjs)，按八倍尺寸合成 SVG 后缩至游戏画布。反曲弓替换原轻弩，沿用 `SSC_Weapon_PnaLightCrossbow`、`SSC_Projectile_PnaBolt` 和 `SSC_Damage_PnaBolt`，原有物品、制作清单与伤害引用保持不变。

## 工业武器与射针的 SVG 导出

用安装了 sharp 的 Node.js 运行 [Export-PnaIndustrial.cjs](Source/Export-PnaIndustrial.cjs)。脚本从表中的八份 SVG 按八倍尺寸渲染，缩至各自的透明画布，再写入 1.7 贴图目录。枪械和短鞭保留黑色外轮廓，射针不加粗黑边。两种射针使用原有的飞行尾迹，PNG 只包含弹体。

短鞭选用第三稿整套，只有待机更新到第三稿。四图使用同一握柄，柄心 (50,128)，残影起点 (85,128)。从金属套口外缘沿各股中线量到刃尖，包含被其他鞭束遮住的部分，每股约 150 px。改姿态时先按游戏角度检查下垂方向，再反向旋回水平画布。导出时保留完整画布，避免独立裁边居中造成握柄跳动。

[首次四姿态原稿与导出](SSC短鞭多姿态原稿选定记录.md)保留旧版高清图和标定过程。此前的[速射针枪](../Development/Completed/SSC速射针枪短鞭画风贴图接入与测试.md)、[精确针枪](../Development/Completed/SSC精确针枪短鞭画风重描边贴图接入与测试.md)和[工业针弹](../Development/Completed/SSC工业针弹贴图接入与测试.md)的实机反馈仅对应各自当时的贴图。

## 太空武器的 SVG 导出

用安装了 sharp 的 Node.js 运行 [Export-PnaSpacer.cjs](Source/Export-PnaSpacer.cjs)。脚本将六份 SVG 按八倍尺寸渲染，再缩至 256×256 写入 1.7 装备目录。两枪共用斜向液位窗，弹体仍用 [太空武器定义](../../1.7/Defs/ThingsDefs/SSC_PnaSpacerWeapons.xml)中的 `Things/Projectile/Charge_Small`、紫色染色和原有尾迹。

丝鞭四张图共用同一握柄。三张手持图的柄心为 (50,128)，出丝口为 (82,128)，从出丝口沿 `axis` 到束梢的弧长均为 172 px。保留完整画布，避免按姿态单独居中。待机角度由[手持绘制](../../Sexslavecraft/ThePatches/Harmony_SSCPnaWhip.cs)设置，[残影](../../Sexslavecraft/common/SSCPnaWhipHitUtility.cs)的起点仍为 (85,128)。

2026-10-20 的[脉冲枪](SSC_PnaPulseGun/README.md)、[投射枪](SSC_PnaProjectorGun/README.md)、[关机握柄](SSC_PnaSilkWhip/README.md)和[三姿态](SSC_PnaSilkWhip/Poses.md)记录用于追溯旧图。旧版 [Python 导出脚本](Export-PnaSpacerGuns-256.py)会用历史原图覆盖两枪的运行 PNG。

## 特效与音效

- 中世纪吹箭与反曲弓箭矢、两种工业射针及太空两种投射物均已接入紫色尾迹；旧简易发射器已移除。尾迹复用 Core `Things/Mote/BrightFlash`，使用普通 Mote 材质、不创建地图灯光；不随模组复制原版图。
- 短鞭命中改为束根为轴的 180° 上半弧向下抽落残影，宽 0.60、峰值不透明度 0.95，复用 Core BrightFlash 和普通 Mote，跟随武器最终矩阵、随回落在 18 tick 内淡出；无新增运行 PNG。原目标前方 128px 弧痕已撤下，原图只作否决试验归档，见[实现记录](../Development/Completed/SSC短鞭紫色弧形命中特效实现与测试.md)，最终上半弧加宽提亮版已获实机正常确认。
- 受药反馈复用 Core `Things/Mote/Heart`，旋转 180°，持续 1.2 秒；没有新增爱心 PNG。
- 短矛命中采用原矛头纹理的刃部遮罩＋Core BrightFlash 柔边光晕。光晕长宽为矛头的 4.5 倍，峰值不透明度 0.8，18 tick 满亮＋30 tick 淡出；仅材质叠画，不增加原版动作或地图灯光。
- 旧尖梭 `SSC_PnaStabSpindle.png` 和对应 Mote 已撤下；它们是历史试验，不应重新打入运行目录。
- 吹箭发射引用原版 `UI/FlickWhoosh`；独立 SoundDef 为 MapOnly，音量 65～75、音调 0.95～1.05、距离 10～45；不复制原版音频、不更改原 UI SoundDef。

- 两把工业气枪引用 Core `Misc/Hiss/HissSmall`，各有独立 SoundDef。速射枪音量 55～65、音调 1.15～1.25、0.12 秒淡出；精确枪音量 65～75、音调 0.85～0.95、0.22 秒淡出。均 MapOnly 空间单发，距离 10～45、maxVoices=12、maxSimultaneous=8，纯 XML、单层、不叠机械辅声；[声音已实机验收](../Development/Completed/SSC工业气动针枪射击音效接入与测试.md)。

## 来源与阶段记录

[短矛改名与横置](../Development/Completed/SSC近战短矛贴图与载体调整.md) · [吹箭筒、紧凑化与声音](../Development/Completed/SSC吹箭筒贴图接入与测试.md) · [轻弩与尾羽弩矢](../Development/Completed/SSC轻弩贴图接入与测试.md) · [金属箭头与整体重绘](../Development/Completed/SSC箭矢金属质感调整与测试.md) · [尾迹](../Development/Completed/SSC投射物紫色拖尾实现与测试.md) · [泛光最终验收](../Development/Completed/SSC短矛命中泛光实现与测试.md)。各阶段的设计认可与实机反馈按原范围保留。
