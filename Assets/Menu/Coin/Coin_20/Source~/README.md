## 20 面额银币表面

`Coin_20.blend` 内含可编辑模型、四个 PBR 材质及打包的表面贴图。游戏使用同目录上一级的 `Coin_20.fbx` 和 URP/Lit 材质实例。银底的微磨纹随光变化，数字、凸缘、齿边和金色日出有各自的光洁度。

| 贴图 | 通道 | 导入 |
| --- | --- | --- |
| `Coin_20_MetallicSmoothness.png` | R 金属度，A 光滑度（1 − 粗糙度），G/B 未用 | 线性，保留 Alpha 和 mipmaps |
| `Coin_20_Normal.png` | RGB 切线空间法线，绿色是 +Y | Normal map、线性、保留 mipmaps |

两张图均为 1024 × 1024，供 `M20_satin` 使用。`M20_polished`、`M20_rim`、`M20_inlay` 使用各自的颜色和光滑度参数。微磨纹只影响法线和光滑度。光泽依赖场景光源和环境反射。

在 Python 环境中安装 NumPy 和 Pillow 后运行 `BuildSilverFinish.py` 可按固定种子重生成两张贴图。修改纹理后，在 Blender 中重新载入并打包贴图即可更新源文件。
