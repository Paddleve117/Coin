# 展区台座 · 深灰细磨花岗岩

DEA-571 展区近景材质小样。保留深灰冷调底色和细粒反光，供主景圆柱石身做同机位替换。每张贴图为 1024 × 1024 PNG，单次平铺对应约 **0.36 m × 0.36 m** 的表面。

运行时底色、法线与 Metallic/Smoothness 图位于 `../../Textures/`，本目录保留粗糙度源图与重导脚本。

## 图层和 Unity 导入

| 文件 | 数据与色彩空间 | 导入和接线 |
| --- | --- | --- |
| `HonedGranite_BaseColor.png` | RGB 底色，sRGB | Default，打开 sRGB，接 Base Map，Base Color 用白色 |
| `HonedGranite_NormalGL.png` | RGB 切线空间法线，线性，OpenGL +Y | Normal Map，Create from Grayscale 与 Flip Green Channel 均关，Normal Scale 从 1.0 起测 |
| `HonedGranite_Roughness.png` | 灰度感知粗糙度，线性，白色更粗糙 | 保留作独立可编辑源。取样时关闭 sRGB |
| `HonedGranite_MetallicSmoothness.png` | 线性 RGBA，RGB 为 0，A 为 `1 − Roughness` | Default，关闭 sRGB，Alpha Source 用 Input Texture Alpha，Alpha Is Transparency 关闭。接 URP Lit 的 Metallic Map，Smoothness Source 选 Metallic Alpha，Smoothness 倍率设 1.0 |

复测导入从 1024、Repeat、Mip Maps、Trilinear、Aniso Level 8 起步。第一轮可以用无压缩导入，便于观察斜视侧壁的微表面。保留所有图的同一套 UV 和材质平铺比例。导入选项见 [URP Lit](https://docs.unity.com/en-us/engine/6000.6/manual/materials-and-shaders/built-in/shaders-in-universalrp/reference/lit-shader) 和 [Normal Map](https://docs.unity.com/en-us/engine/6000.6/manual/materials-and-shaders/textures/textures-reference/texture-type-normal-map)。

## 圆柱侧壁

以展区样片场景的 1 Unity 单位 = 1 m 为首测假设。侧壁 U 沿周向弧长展开，V 沿竖直高度展开，接缝放背面并拆开 UV 顶点。若周向 UV 原本为 0–1，将 U 末端设为 `round(2πr / 0.36)`，用整次重复闭合。V 用相对高度除以 0.36。样片 20 面额台座的石身半径约 0.584 m，侧面全高约 0.305 m，对应 U 0–10、V 0–0.85。顶面按平面距离 ÷ 0.36 投影。更新 UV 后重算切线。

## 素材和重导

源材质由 Charlotte Baglioni 制作，整幅原图宽 2.30 m。三张图同位裁取石板内部，利用额外边缘像素混合出连续平铺，保留矿物颗粒。底色微调为冷灰，粗糙度以约 0.68 为中心，法线保留 +Y 方向。平铺尺度由原图比例换算，`1280 ÷ 8192 × 2.30 m ≈ 0.36 m`。[Poly Haven Granite Tile](https://polyhaven.com/a/granite_tile) · [CC0 许可](https://polyhaven.com/license)

把以下三张原图放在同一个目录，保留文件名。

- [granite_tile_diff_8k.jpg](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/8k/granite_tile/granite_tile_diff_8k.jpg)
- [granite_tile_nor_gl_8k.jpg](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/8k/granite_tile/granite_tile_nor_gl_8k.jpg)
- [granite_tile_rough_8k.jpg](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/8k/granite_tile/granite_tile_rough_8k.jpg)

在本目录运行，脚本顶部可调整裁切、底色、粗糙度和法线强度。

```bash
uv run BakeHonedGranite.py PATH_TO_SOURCE_MAPS --output PATH_TO_OUTPUT
```

原贴图小样已检查双向平铺、PNG 通道和两种光向。DEA-571 技术美术随后在 1080p 同机位复测了圆柱 UV 和背缝。
