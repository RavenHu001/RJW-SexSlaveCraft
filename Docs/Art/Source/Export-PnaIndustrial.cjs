// 在可解析 sharp 的 Node.js 环境运行 node Docs/Art/Source/Export-PnaIndustrial.cjs。
const path = require('node:path');
const sharp = require('sharp');

const textures = path.resolve(__dirname, '../../../1.7/Textures/Things');
const equipment = [
  'SSC_PnaNeedleRepeater',
  'SSC_PnaNeedleRifle',
  'SSC_PnaShortWhip',
  'SSC_PnaShortWhip_Idle',
  'SSC_PnaShortWhip_Attack',
  'SSC_PnaShortWhip_Recovery',
];
const projectiles = ['SSC_PnaRepeaterNeedle', 'SSC_PnaRifleNeedle'];

async function exportGroup(folder, names, size) {
  for (const name of names) {
    // 保留完整画布。短鞭各姿态共用柄心 (50,128)，射针的飞行轴为 x=64。
    const source = path.join(__dirname, name + '.svg');
    const image = await sharp(source, { density: 72 * 8 }).png().toBuffer();
    await sharp(image).resize(size, size).png().toFile(path.join(textures, folder, name + '.png'));
  }
}

async function exportTextures() {
  await exportGroup('Item/Equipment', equipment, 256);
  await exportGroup('Projectile', projectiles, 128);
}

exportTextures().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
