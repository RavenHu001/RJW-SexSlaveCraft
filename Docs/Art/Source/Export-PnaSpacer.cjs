// 在可解析 sharp 的 Node.js 环境运行 node Docs/Art/Source/Export-PnaSpacer.cjs。
const path = require('node:path');
const sharp = require('sharp');

const equipment = path.resolve(__dirname, '../../../1.7/Textures/Things/Item/Equipment');
const names = [
  'SSC_PnaPulseGun',
  'SSC_PnaProjectorGun',
  'SSC_PnaSilkWhip',
  'SSC_PnaSilkWhip_Idle',
  'SSC_PnaSilkWhip_Attack',
  'SSC_PnaSilkWhip_Recovery',
];

async function exportTextures() {
  for (const name of names) {
    // 保留整张画布。三张手持丝鞭共用柄心 (50,128)，不得按各自的透明边界裁切。
    const source = path.join(__dirname, name + '.svg');
    const image = await sharp(source, { density: 72 * 8 }).png().toBuffer();
    await sharp(image).resize(256, 256).png().toFile(path.join(equipment, name + '.png'));
  }
}

exportTextures().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
