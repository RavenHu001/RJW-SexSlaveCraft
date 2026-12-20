// 在可解析 sharp 的 Node.js 环境运行 node Docs/Art/Source/Export-PnaMedieval.cjs。
const path = require('node:path');
const sharp = require('sharp');

const textures = path.resolve(__dirname, '../../../1.7/Textures/Things');
const assets = [
  ['Item/Equipment', 'SSC_PnaShortSpear', 256],
  ['Item/Equipment', 'SSC_PnaBlowpipe', 256],
  ['Item/Equipment', 'SSC_PnaRecurveBow', 256],
  ['Projectile', 'SSC_PnaDart', 128],
  ['Projectile', 'SSC_PnaBolt', 128],
];

async function exportTextures() {
  for (const [folder, name, size] of assets) {
    // 先按 8 倍尺寸合成所有遮挡，再整体缩小。保留画布中心和矛尖泛光的采样范围。
    const source = path.join(__dirname, name + '.svg');
    const image = await sharp(source, { density: 72 * 8 }).png().toBuffer();
    await sharp(image).resize(size, size).png().toFile(path.join(textures, folder, name + '.png'));
  }
}

exportTextures().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
