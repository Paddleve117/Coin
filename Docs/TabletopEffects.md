# 桌面侧光与可调景深

效果包基于 DEA-562 的 `66e5ceed72f52ce967d85180d30b836a1f769a7e`，使用 Unity 6000.6.11f1 和 URP 17.6.0。适用场景为 `Assets/Scenes/TabletopCastle.unity`。

| 资源 | 路径 | GUID |
| --- | --- | --- |
| 灯光及 Volume 预制体 | `Assets/TabletopEffects/Tabletop Lighting Rig.prefab` | `5099de3efb26cd2ecbd17c67ce3e7f7e` |
| 原 Tabletop Focus Profile | `Assets/Scenes/TabletopCastle/Tabletop Focus.asset` | `70a6773898df80dbca9fb1b3337343b8` |
| 基线正式场景 | `Assets/Scenes/TabletopCastle.unity` | `03f5849adf750a7b28f4c8041ab3a1b0` |

## 接入场景

1. 把 `Tabletop Lighting Rig` 放在场景根层，位置和旋转归零、缩放设为 1。预制体含 `Directional Light` 和 `Tabletop Focus` 两个子对象。
2. 用预制体内的方向光和 Volume 替换场景里原来两个同名的根对象。将 `Window > Rendering > Lighting > Environment > Sun Source` 指向预制体内的 `Directional Light`。保留场景现有的 Gradient 环境光，Sky、Equator、Ground 分别为 `#B4C0CB`、`#9A9DAB`、`#847062`。
3. 沿用原 `Main Camera` 的位置、姿态及 34° 竖直 FOV，近／远裁剪面为 0.08／45。相机使用 URP Base 和默认 Renderer，开启 Render Shadows 与 Post Processing，Volume Mask 包含 `Default`，Depth Texture 使用 Pipeline Settings。以 `PC` 质量档验证，`PC_RPAsset` 启用了深度纹理、主光阴影和软阴影。
4. 在 Game 视图选 1440×810 进入 Play Mode。确认主堡的瓦沿、城垛和门洞仍清楚，蓝顶前塔和远岸建筑逐渐失焦。按下节关闭景深，检查棋子圆底座旁的方向性投影，然后恢复 Bokeh。

方向光为 Realtime，旋转约为 `(36°, −53°, 0°)`，色值 `#FFE3BD`，强度 2.1，软阴影强度 0.84。URP 沿用 `PC_RPAsset` 的阴影 Bias 和 Normal Bias。棋子网格需要投射阴影，桌面需要接收阴影。

## 调焦和开关

- 选择 `Tabletop Lighting Rig/Tabletop Focus`。Volume 位于 `Default` 层，Mode 为 Global，Priority 为 1，Weight 为 1，引用原 `Tabletop Focus` Profile。
- 展开 `Depth Of Field`。开启时把已勾选 Override 的 `Mode` 设为 `Bokeh`，关闭时设为 `Off`。这样可保留相机的其他后处理与侧光投影。
- 默认 `Focus Distance` 为 9.413717，`Aperture` 为 f/4，`Focal Length` 为 210 mm。将目标点沿相机前向的深度填入 Focus Distance，再以 Game 视图微调。需要放宽清晰范围时增大 Aperture 的 f 值，或减小 Profile 中的 Focal Length。保留这三项的 Override 勾选。
- Inspector 编辑共享 Profile 会修改该资产。临时对照可复制 Profile 给场景副本，或在 Play Mode 使用 Volume 的实例 Profile。交回父单前恢复默认值。

Bokeh 参数的 Unity 说明见 [URP Depth of Field Volume Override](https://docs.unity.com/en-us/engine/6000.6/manual/post-processing-and-full-screen-effects/urp/effect-list/depth-of-field-urp/volume-override-reference)。
