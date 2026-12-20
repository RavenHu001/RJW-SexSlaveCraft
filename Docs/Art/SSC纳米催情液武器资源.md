# SSC 纳米催情液武器资源

首批资源归属 **2.4.3（仅 1.7）**：三代九武器的专用美术和对应反馈已交付。先读[太空完成核对](../Development/Completed/SSC太空时代纳米催情液武器完成核对.md)确认最终状态；两枪保留已认可的原版声音，两代鞭子后续音效暂缓。原稿、导出和验收日期保留。

首批资源核对：2026-10-20，仅用于 1.7 开发分支；1.6／Common 基线不变。所有下表 PNG 均为真实透明 RGBA。原始图、生成提示词、导出脚本与阶段备份的具体记录见对应实现文档，不将本机 `.builds/` 临时文件视为发布资源。

[工业完成核对](../Development/Completed/SSC工业时代纳米催情液武器完成核对.md) · [首批完成核对](../Development/Completed/SSC武器拓展首批完成核对.md) · [美术索引](README.md)

2026-10-20 后续：脉冲枪已明确回选 `exec-511d72eb` 的单槽分层、重描边暗色版，导出256px并同步本机，drawSize=1.05，本轮效果已获认可，授权提交；[检查记录](../Development/Completed/SSC脉冲枪单槽分层贴图接入与检查.md)。投射枪现已认可 `exec-c42a1a6e` 的长条光学舱重描边v4并导出256px同步本机，drawSize=1.25，本轮效果已获认可，授权提交；[检查记录](../Development/Completed/SSC投射枪长条瞄具重描边贴图接入与检查.md)。此前两枪验收见[历史记录](../Development/Completed/SSC太空两枪256px贴图接入与检查.md)。

| 资源 | 画布与方向 | 游戏参数 | 说明 |
| --- | --- | --- | --- |
| [太空脉冲枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaPulseGun.png) | 256×256，水平朝右；内容240×90，偏移(8,83) | drawSize=1.05，既有装备配置 | 完全侧视、单紫槽与下方分层嵌板、重黑边暗色版；[源图与参数](SSC_PnaPulseGun/README.md)，已同步，本轮效果已获认可，授权提交 |
| [太空投射枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaProjectorGun.png) | 256×256，水平朝右；内容240×64，偏移(8,96) | drawSize=1.25，既有装备配置 | 长条光学舱融合上壳、单紫槽、局部护木分层及加重黑边；[源图与参数](SSC_PnaProjectorGun/README.md)，原稿已认可，已同步，本轮效果已获认可，授权提交 |
| [太空丝鞭待机](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip_Idle.png) | 256×256，柄长64.16px | 手持1.75，待机45° | 三姿态共用柄心(50,128)，已获实机认可并授权提交，见[接入记录](../Development/Completed/SSC太空丝鞭三姿态接入与测试.md) |
| [太空丝鞭挥击](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip_Attack.png) | 256×256，柄长63.99px | 手持1.75，6tick挥击 | 维护者回选exec-5d89847e，命中／打空均播放；命中复用工业残影 |
| [太空丝鞭回落](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip_Recovery.png) | 256×256，柄长63.88px | 手持1.75，12tick回落 | 共用姿态清理与残影时钟，随后恢复待机 |
| [太空丝鞭关机物品图](../../1.7/Textures/Things/Item/Equipment/SSC_PnaSilkWhip.png) | 256×256，水平朝右；内容240×66 | 物品drawSize=0.75，手持另用三姿态1.75 | v2加强黑边并缩小显示，已获实机认可并授权提交；见[图稿与接入](SSC_PnaSilkWhip/README.md)，三个动作姿态已按指定原稿导出并接入，已获实机认可并授权提交 |
| [工业精确针枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaNeedleRifle.png) | 256×256，水平朝右；枪体240×67 | drawSize=1.25，既有握持配置 | 当前为回选构型的短鞭画风重描边版，局部护木、灰紫枪身及银灰高光；[本轮接入](../Development/Completed/SSC精确针枪短鞭画风重描边贴图接入与测试.md)，已获维护者认可并授权提交 |
| [工业速射针](../../1.7/Textures/Things/Projectile/SSC_PnaRepeaterNeedle.png) | 128×128，针尖朝上；图形24×106 | drawSize=0.4 | 银灰针尖、紫色载药管、深灰硬质尾翼，见[接入记录](../Development/Completed/SSC工业针弹贴图接入与测试.md)；已获维护者认可并授权提交 |
| [工业精确针](../../1.7/Textures/Things/Projectile/SSC_PnaRifleNeedle.png) | 128×128，针尖朝上；图形26×112 | drawSize=0.4 | 同系列较长载药段，统一缩放倍率，见[接入记录](../Development/Completed/SSC工业针弹贴图接入与测试.md)；已获维护者认可并授权提交 |
| [工业速射针枪](../../1.7/Textures/Things/Item/Equipment/SSC_PnaNeedleRepeater.png) | 256×256，水平朝右；枪体240×105 | drawSize=1.05，既有握持配置 | 当前为短鞭画风重描边版：深灰紫枪身、黑色描边、银灰高光；见[本轮接入](../Development/Completed/SSC速射针枪短鞭画风贴图接入与测试.md)，已获维护者认可并授权提交 |
| [工业短鞭](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip.png) | 256×256，握柄在左、三股鞭束向右 | drawSize=1.4，沿用现有装备角度 | 本轮统一放大及柄心校正已获实机认可并授权提交，见[握持校正](../Development/Completed/SSC工业短鞭握持锚点校正.md)和[缩放调整](../Development/Completed/SSC工业短鞭绘制缩放调整.md)；当前为新版物品图，另接待机／挥击／回落；柄部共同标定，见[原四姿态实现](../Development/Completed/SSC短鞭四姿态接入与测试.md)，原批次已获实机认可；[旧单图验收](../Development/Completed/SSC工业短鞭贴图接入与测试.md)保留原范围 |
| [短鞭待机](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip_Idle.png) | 256×256，统一柄部标定 | drawSize=1.4，待机柄尾向下斜 45° | 手持待机图，允许鞭束回垂交叠 |
| [短鞭挥击](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip_Attack.png) | 256×256，统一柄部标定 | drawSize=1.4，挥击 6 tick | 每次实际近战出手播放，包括打空；姿态不决定施药 |
| [短鞭回落](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortWhip_Recovery.png) | 256×256，统一柄部标定 | drawSize=1.4，回落 12 tick | 随后恢复待机，命中残影共享该时钟 |
| [短矛](../../1.7/Textures/Things/Item/Equipment/SSC_PnaShortSpear.png) | 256×256，水平朝右 | drawSize=1，无额外装备角度 | [第十二稿](Source/SSC_PnaShortSpear.svg)，直木杆、金属尾套和紫色叶形阔刃。刃根位于 x=183，沿用命中泛光范围 |
| [吹箭筒](../../1.7/Textures/Things/Item/Equipment/SSC_PnaBlowpipe.png) | 256×256，水平朝右 | drawSize=1，角度 0 | [第十三稿](Source/SSC_PnaBlowpipe.svg)，左侧木吹口，右侧金属管口，筒下固定一支备箭 |
| [反曲弓](../../1.7/Textures/Things/Item/Equipment/SSC_PnaRecurveBow.png) | 256×256，弦在左，朝右 | drawSize=1，角度 0 | [第十稿](Source/SSC_PnaRecurveBow.svg)，空弦、紫色握把。装备与发射均使用原版 `Bow_Recurve` |
| [吹箭投射物](../../1.7/Textures/Things/Projectile/SSC_PnaDart.png) | 128×128，箭头朝上 | drawSize=0.5 | [第十四稿](Source/SSC_PnaDart.svg)，叶形箭尖、木杆和米色纤维尾塞 |
| [反曲弓箭矢](../../1.7/Textures/Things/Projectile/SSC_PnaBolt.png) | 128×128，箭头朝上 | drawSize=0.6 | [第十四稿](Source/SSC_PnaBolt.svg)，棱形箭尖、细木杆、灰色尾羽和弦槽 |

2026-12-20 更新了中世纪三件武器和两种弹体。维护者实机测试后反馈未发现问题，见[本批记录](../Development/开发更新记录.md#2026-12-20-中世纪-pna-武器与弹体重绘)。武器保留粗黑轮廓，弹体不加粗黑边。用安装了 sharp 的 Node.js 运行 [导出脚本](Source/Export-PnaMedieval.cjs)，按八倍尺寸合成 SVG 后缩至游戏画布。反曲弓替换原轻弩，沿用 `SSC_Weapon_PnaLightCrossbow`、`SSC_Projectile_PnaBolt` 和 `SSC_Damage_PnaBolt`，原有物品、制作清单与伤害引用保持不变。

## 短鞭多姿态原稿与接入

物品、待机、抽击与回落四张原稿已选定并保存，具体文件、生成来源、SHA-256 与预览见[原稿选定记录](SSC短鞭多姿态原稿选定记录.md)。待机采用柄尾在左、三股鞭束朝柄尾回垂并交叠的版本。物品／待机为 1774×887，抽击／回落为 2172×724；回落最终采用维护者回选的 `exec-e2027163-803d-4eb9-af25-260d312b597b.png`。已分别导出 256×256 透明版本，按柄长约 80 px、柄轴中心 (50,128) 标定对齐；原稿保留，已替换物品运行图并接入三种手持姿态：出手后 6 tick 挥击、12 tick 回落，再恢复待机；待机仅绕共同柄心改为柄尾向下斜 45°，挥击／回落保留原版方向与镜像；持鞭近战每次实际出手均播放，含打空、柄击和拳击，但后两者仍不施药；不额外发光，修正批次已获实机认可。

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
