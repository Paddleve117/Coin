# 沙盘直接布光与可调景深

DEA-566 的单点光版以首图提交 `0e1ea5bb153a9838bfe6be8062ad3eb27758f19c` 为对照，使用 Unity 6000.6.11f1 和 URP 17.6.0。正式接入由场景集成工程师在 `Assets/Scenes/TabletopCastle.unity` 完成。

| 资源 | 路径 | GUID |
| --- | --- | --- |
| 灯光及 Volume 预制体 | `Assets/TabletopEffects/Tabletop Lighting Rig.prefab` | `5099de3efb26cd2ecbd17c67ce3e7f7e` |
| 全局 Volume Profile | `Assets/Scenes/TabletopCastle/Tabletop Focus.asset` | `70a6773898df80dbca9fb1b3337343b8` |
| 沙盘专用 Lighting Settings | `Assets/TabletopEffects/Tabletop Direct Lighting.lighting` | `f0ba47c80f217b812825378a31289c84` |

## 接入场景

1. 在原机位场景使用已有的 `Tabletop Lighting Rig` 预制体实例，根节点放在原点且缩放为 1。确认场景只有 `Gate Fill (Point)` 一盏灯和一份全局 Volume，在 `Window > Rendering > Lighting > Environment` 清空 `Sun Source`，保存场景以移除已删除灯光的引用。
2. 单独打开沙盘场景。在 Lighting 窗口的 `Scene` 页赋予 `Tabletop Direct Lighting`，核对 `Realtime Global Illumination` 和 `Baked Global Illumination` 均关闭，`Bake On Scene Load` 为 `Never`。从 `Generate Lighting` 下拉选择 `Clear Baked Data`，保存场景并确认 Lighting Data Asset 为空。此操作作用于所有打开的场景。
3. 在 `Environment` 页设置 `Environment Lighting > Source` 为 `Color` 并将 `Ambient Color` 设为黑色，`Environment Reflections > Intensity Multiplier` 设为 0。保存后重新打开场景核对值。
4. 用 `PC` 质量档进入 1440×810 的 Game 视图。保留原主镜头的机位、34° 竖直 FOV、0.08／45 裁剪面及 URP Base 相机设置，开启 Render Shadows 和 Post Processing，Volume Mask 包含 `Default`。复查城门阴影的石墙、棋子底座投影和砂砾。

城门点光 `Gate Fill (Point)` 为 Realtime，局部位置为 `(−0.8, 1.65, −3.3)`，颜色 RGBA 为 `(0.88, 0.94, 1, 1)`，强度 8.5，范围 9，软阴影强度 0.65，阴影分辨率使用 Medium（PC 档每面 512）。`Tabletop Focus` 使用 Neutral 色调映射，Saturation 为 −5。

以 Unity 重新打开场景核对两个 GI 开关和 Sun Source。Play Mode 中应有 1 盏实时点光、0 盏定向光、0 张 lightmap、0 个已烘焙 Light Probe、0 个 Reflection Probe、0 个分配了光照贴图的 MeshRenderer。点光的烘焙状态应为 false。

Lighting 窗口各设置见 [Unity Lighting window reference](https://docs.unity.com/en-us/engine/6000.6/manual/lighting-overview/lighting-reference/lighting-window)。

## 调焦和开关

- 选择 `Tabletop Lighting Rig/Tabletop Focus`。Volume 位于 `Default` 层，Mode 为 Global，Priority 为 1，Weight 为 1，引用原 `Tabletop Focus` Profile。
- 展开 `Depth Of Field`。开启时把已勾选 Override 的 `Mode` 设为 `Bokeh`，关闭时设为 `Off`。这样可保留相机的其他后处理与侧光投影。
- 默认 `Focus Distance` 为 9.413717，`Aperture` 为 f/4，`Focal Length` 为 210 mm。将目标点沿相机前向的深度填入 Focus Distance，再以 Game 视图微调。需要放宽清晰范围时增大 Aperture 的 f 值，或减小 Profile 中的 Focal Length。保留这三项的 Override 勾选。
- Inspector 编辑共享 Profile 会修改该资产。临时对照可复制 Profile 给场景副本，或在 Play Mode 使用 Volume 的实例 Profile。交回父单前恢复默认值。

Bokeh 参数的 Unity 说明见 [URP Depth of Field Volume Override](https://docs.unity.com/en-us/engine/6000.6/manual/post-processing-and-full-screen-effects/urp/effect-list/depth-of-field-urp/volume-override-reference)。
