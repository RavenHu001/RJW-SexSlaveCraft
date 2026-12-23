# 开发维护入口

**SSC 2.5.7 于 2026-12-23 正式发布。** 52 套回归、6189/6189 项和两项资源检查通过。[发布页](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/tag/v2.5.7) · [下载 ZIP](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/download/v2.5.7/RJW-SexSlaveCraft-TieJin-Modify-2.5.7.zip) · [SHA-256](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/download/v2.5.7/RJW-SexSlaveCraft-TieJin-Modify-2.5.7.zip.sha256)

**SSC 2.5.6 于 2026-12-18 正式发布。** 52 套回归、6072/6072 项及两项资源检查通过。 [下载 2.5.6](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/tag/v2.5.6) · [正式发布归档](../Releases/2.5.6/2.5.6版本验证.md#ssc-256-release)

**SSC 2.5.4 于 2026-11-29 正式发布。** 完整门禁通过 52 套、6014/6014 项。 [下载 2.5.4](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/tag/v2.5.4) · [发布归档](../Releases/2.5.4/2.5.4版本验证.md#ssc-254-release)

当前正式基线为 [SSC 2.5.7](../Releases/2.5.7/2.5.7版本验证.md#ssc-257-release)，1.6／Common 保留 SSC 2.4.1。

[文档总索引](../README.md) · [开发资料](../Development/README.md) · [发布索引](../Releases/README.md) · [文档维护约定](文档维护约定.md)

较早的发布状态与维护入口说明已移至[导航沿革](../Development/Reference/History/索引沿革/文档导航历史摘录.md)，当前索引只提供用途和流程入口。

## 推荐阅读顺序

1. [发布与打包](发布与打包.md)：先确认环境、依赖、版本基准和常用命令。
2. [测试说明索引](../../Tests/README.md)：按改动选择专项，查看自动检查与实机步骤。
3. [发布与验证索引](../Releases/README.md)：准备对应版本的交付说明、验证记录和公告。
4. [文档维护约定](文档维护约定.md)：新增、归档、移动和检查文档时使用。

## 按任务选择

| 任务 | 入口 |
| --- | --- |
| 配置本地开发环境、编译 DLL | [发布与打包](发布与打包.md) |
| 跑回归或安排实机验证 | [Tests](../../Tests/README.md) · [待验收事项](../Development/Verification/README.md) |
| 生成安装 ZIP 与校验文件 | [发布与打包](发布与打包.md) |
| 查已发布包和历史门禁 | [版本发布与验证](../Releases/README.md) |
| 新增说明、整理资料或准备对外简介 | [文档维护约定](文档维护约定.md) |

根目录 `Releases/` 是本地产物目录，`Docs/Releases/` 是版本文档目录。具体命令及参数统一维护在流程正文，索引只负责导航。


全仓文件按[目录归属规则](文档维护约定.md#仓库文件归属)放置；独立工具见[Tools](../../Tools/README.md)，退役实现与旧调查见[Archive](../../Archive/README.md)。本地输出与历史附件保持原位置，整理目录不隐含执行工具、同步或重新发布。
