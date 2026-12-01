# 夹丝压花磨砂玻璃 Playground

在 Unity 打开 `Assets/Playground/Playground.unity`，将 Game 视图设为 16:9。进入 Play 后用 F1 查看五枚硬币，用 F2 至 F4 查看 20 面额的正面、背面和近侧面。Space 开始转币，再按恢复原始姿态。完整操作与照明说明见 [Playground](Playground.md)。

`Tools > Coin > Export Wired Frosted Glass Renders` 从保存的统一场景导出一张 2560 × 960 的五币总览，以及同一个 20 面额实例的 1600 × 1440 正面、背面和近侧面 PNG。

## 材质与接入

`WiredFrostedGlass.shader` 使用项目的 URP 17.6。演示通过场景 Prefab 实例覆盖复用 DEA-561 的五个 FBX 和原始面额、徽记、齿边及装饰网格。18 个玻璃材质实例使用同一浅绿透射色和钢丝参数，通过磨砂、粗糙度和高光参数区分底面、凸起与齿边。

| 面额 | MeshRenderer | 已覆写的材质槽 |
| --- | ---: | ---: |
| 1 | 16 | 18 |
| 5 | 11 | 13 |
| 10 | 16 | 18 |
| 20 | 40 | 42 |
| 160 | 58 | 60 |
| 合计 | 141 | 151 |

- 复用到其他硬币时，每个部件须共享同一个网格局部坐标系，并采用一致的 Glass Center、Axis Across Thickness、Glass Diameter、Glass Thickness、Index of Refraction 和 Wire 参数。场景使用等比缩放。光线路径从当前可见表面折射到币体中面，正反面共用同一张连续钢丝网，丝线在外圈内收口。
- 渲染相机需开启 URP 的 Opaque Texture 和 Depth Texture。两项设置均写在演示相机上。着色器从不透明背景取样，按背景距离控制九点模糊半径，并用深度排除前景取样。透明队列中的深度写入保留币体和浮雕的最近表面。此方案以独立玻璃物体和不透明背景为使用条件。多层透明物体互相折射及透射阴影未实现。
- 玻璃读取环境反射及主光。统一场景使用工作室反射 Cubemap 与斜向主光，暖色及冷色洗墙光为明暗条板提供层次。细节相机通过 `TransparentFX` 层滤掉其余四枚硬币，便于从同一个 20 面额实例取景。
- 橘皮使用线性 RG 斜率贴图和局部三平面采样，贴图由 `Source~/BakeOrangePeel.py` 生成。在该目录运行 `uv run --with numpy --with pillow BakeOrangePeel.py` 可重烘。贴图导入设为 Linear、Repeat，启用 mipmap。

Hankz 的教程提供色调和光学实现参考。复用了演示的浅绿透射常量及圆滑 Voronoi 压花、深度感知模糊、夹丝表面折射和微表面高光思路。现有 URP/Lit 金属材质用于不透明表面。本次编写的 URP HLSL 透射实现使用相机纹理做九点采样，并将平板网纹改为硬币中面上的折射交点。 [Hankz 的教程](https://shader02.hkz404.com/lessons/wired-frosted-glass/) · [Unity URP 相机纹理文档](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/universalrp-asset.html)
