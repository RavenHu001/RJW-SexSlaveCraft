// 在可解析 sharp 的 Node.js 环境运行 node Docs/Art/Source/Export-Emitters.cjs。
const path = require('node:path');
const sharp = require('sharp');

const buildings = path.resolve(__dirname, '../../../1.7/Textures/Things/Building');
const assets = [
  ['SSC_AphrodisiacCenser', 256],
  ['SSC_AphrodisiacAtomizer', 128],
  ['SSC_PnaMistEmitter', 128],
  ['SSC_AphrodisiacEmitter', 256],
];

async function exportTextures() {
  for (const [name, size] of assets) {
    // 单格建筑按完整画布定位，保留各自的透明留白和底边落点。
    const source = path.join(__dirname, name + '.svg');
    const image = await sharp(source, { density: 72 * 8 }).png().toBuffer();
    await sharp(image).resize(size, size).png().toFile(path.join(buildings, name + '.png'));
  }
}

exportTextures().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
