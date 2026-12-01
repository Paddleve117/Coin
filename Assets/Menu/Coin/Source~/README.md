## 1、5、10、160 面额金属表面

每个 `.blend` 包含可编辑模型、原 FBX 材质槽对应的 PBR 节点，以及已打包的贴图。Unity 使用项目中原有的 FBX 和 URP/Lit 材质实例。20 面额的银金样片源文件在 `../Coin_20/Source~/`。

| 面额 | 缎面金属 | 抛光部位 |
| --- | --- | --- |
| 1 | 冷灰钛，短而浅的细磨纹 | 略亮的数字倒角和凸缘 |
| 5 | 浅冷铝，较长的定向拉丝 | 数字、山纹和边缘 |
| 10 | 红暖铜，细密的交错磨纹 | 数字、潮纹和齿边 |
| 160 | 暖金，细短而均匀的磨纹 | 金色凸缘、银色罗盘和独立的蓝珐琅 |

| 贴图 | 通道 | 导入 |
| --- | --- | --- |
| `*_MetallicSmoothness.png` 或 `Coin Metallic Smoothness.png` | R 金属度，A 光滑度（1 − 粗糙度），G/B 未用 | 线性，保留 Alpha 和 mipmaps |
| `*_Normal.png` 或 `Coin Normal.png` | RGB 切线空间法线，绿色为 +Y | Normal map、线性、保留 mipmaps |

两类贴图均为 1024 × 1024，用于各币的缎面底。纹理通过法线和光滑度响应灯光，凸缘、浮雕和嵌饰使用各自的材质参数。160 的蓝珐琅使用非金属材质。

在此目录运行 `uv run --with numpy --with pillow BuildCoinFinishes.py` 可按固定种子重生成四套贴图。贴图改完后，可在 Blender 中重新载入并打包到相应源文件。
