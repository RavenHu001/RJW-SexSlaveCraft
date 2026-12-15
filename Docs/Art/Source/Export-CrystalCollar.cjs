// 在可解析 sharp 的 Node.js 环境运行 node Docs/Art/Source/Export-CrystalCollar.cjs。
// 保留方案 B 的金色 SVG 原稿。两次渲染共用全部路径和遮挡顺序，尤其是穿过扣眼的活动环。
const fs = require('node:fs');
const path = require('node:path');
const sharp = require('sharp');

const source = fs.readFileSync(path.join(__dirname, 'SSC_CorruptionCrystalCollar.svg'), 'utf8');
const output = path.resolve(__dirname, '../../../1.7/Textures/Things/Item/SSC_CorruptionCrystalCollar');

// 原稿金色 -> [中性金属明度，材质遮罩红通道]。高光少吃染色，保留深色金属的反光。
// 其余填色和描边在遮罩中用黑色覆盖下层金属，防止染到衬里、结晶缝隙和轮廓。
const metal = {
  '9c6d48': [116, 255], '9d602e': [105, 255], a66d3b: [115, 255],
  a77542: [125, 255], ae723d: [122, 255], ce9651: [159, 255],
  d9aa61: [179, 255], daab63: [180, 255], e0af60: [185, 255],
  edc072: [202, 245], f3c574: [207, 245], f6ce80: [216, 240],
  f7d791: [224, 235], ffd990: [228, 225], ffe4a0: [236, 210],
  ffeaac: [241, 195], ffebac: [242, 195], ffebaf: [243, 195],
  ffefbb: [247, 160], fff1bb: [249, 150], fff2c3: [250, 135],
  fff7d9: [254, 92], fff8d6: [255, 85], fff9d9: [255, 80],
};

function recolor(mask) {
  return source.replace(/(fill|stroke)="#([0-9a-f]{6})"/gi, (original, attr, color) => {
    const entry = metal[color.toLowerCase()];
    if (!entry && !mask) return original;
    const [gray, tint] = entry || [0, 0];
    return attr + '="rgb(' + (mask ? [tint, 0, 0] : [gray, gray, gray]).join(',') + ')"';
  });
}

async function render(svg, mask = false) {
  // 先固定 2048 像素栅格，再与选定预览同样缩小，避免 SVG 加载器直接按目标尺寸绘制。
  const large = await sharp(Buffer.from(svg), { density: 576 }).png().toBuffer();
  const image = sharp(large).resize(256, 256);
  const layer = mask ? image.flatten({ background: '#000000' }) : image;
  return layer.raw().toBuffer({ resolveWithObject: true });
}

async function exportCollar() {
  fs.mkdirSync(output, { recursive: true });
  const original = await render(source);
  const main = await render(recolor(false));
  const mask = await render(recolor(true), true);
  // 缩小会把相邻金属的颜色混入黑边。红通道为零处直接保留选定稿的像素。
  for (let i = 0; i < main.info.width * main.info.height; i++) {
    if (mask.data[i * 3] === 0) original.data.copy(main.data, i * 4, i * 4, i * 4 + 4);
  }
  await sharp(main.data, { raw: main.info }).png().toFile(path.join(output, 'Collar.png'));
  await sharp(mask.data, { raw: mask.info }).png().toFile(path.join(output, 'Collar_m.png'));
}

exportCollar().catch(error => { console.error(error); process.exitCode = 1; });
