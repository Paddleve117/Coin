# Playground 玻璃透光与双区画质

效果包位于 `Assets/Playground/GlassLighting`。视觉基准是 DEA-571 的 `b3861f811717a5ff188273ad3af759329f99d7f0`，沿用光损失、聚光增益、透射和夹丝参数。运行时用同一组光线从两面和 45° 倒角追踪至水平接收面。圆形侧壁和倒角用解析曲面求交，避免旋转时跨越参考烘焙的多边形侧边。着色器在台面叠加淡青透光和亮带，每个展区最多五枚完整币。

## Scene 接入

1. 在展区和破碎工作台各放一个 `Glass Light Projector.prefab`。Prefab 已引用 Compute 和投影 Shader。
2. 展区的 `Source Root` 指向 `Glass gallery/Glass coins`。在五枚币各自的 `Planchet` 网格上挂 `GlassLightSource`，`Opaque Shadow Proxy` 绑定各自的 `Contact shadow` Renderer。有效的动态投影会接管旧代理，关闭组件后恢复原代理状态。相机数组绑定展区的 F1–F4 相机。
3. 工作台的 `Source Root` 指向场景里的 `Fracture Demo` 实例。在该实例的 `Inactive spawn templates/DEA-569 glass 20/DEA-569 original rendering/Planchet` 上挂 `GlassLightSource`，相机数组绑定 `Bench camera`。生成使用完整玻璃币模板。替换时原物件会先停用，碎块继续使用自身材质和几何，也可继续投普通软阴影。
4. 各区的 `Receiver` 用空物件，中心贴在不透明台面顶面，保持世界水平。其本地 X/Z 从 −0.5 到 +0.5，缩放等于平坦顶面的宽和深，可以绕 Y 旋转。范围收在倒角和接缝内，投影由实体布景遮挡。展区接长展台平顶，工作台接 `Workbench` 平顶。若展台更换尺寸、高度或位置，重新对齐接收面。
5. `Source Light` 绑定照向台面的暖光，例如展区 `Gallery softbox`、工作台 `Amber work light`，支持 Spot 和 Point。灯源应高于完整币。展区样片以展区根为原点，暖光位置 (−3.00, 3.75, −3.28)，瞄点 (−0.45, 0.10, 0.40)，锥角 66° / 27°，射程 12 m。最终灯位随正式台面和币位校准。活跃区由已绑定相机控制。

`GlassLightSource` 从网格和材质读取轴、尺寸和折射率，当前五枚币的材质折射率为 1.48。使用圆形、刚性玻璃币坯，适合统一缩放。台面投影是单光源的乘色叠加，落点更新取决于完整币、灯和接收面的实际姿态。静止光照缓存，每次变动重新计算，无跨帧累积和手动烘焙。计算和绘制限于激活相机的分区。投影层复用台面照明，现有币面折射继续采样 URP Opaque Texture。

## 双区软阴影、接触阴影和抗锯齿

在总控物件上挂 `PlaygroundImageQuality`。绑定展区 F1–F4、工作台相机、现有主光和每区两盏灯。应用以下 Soft、URP 灯光自定义偏移。共用主光沿用展区样片强度 0.90。

| 绑定 | 现有 Rig 对应灯 | 强度 | Depth Bias | Normal Bias |
| --- | --- | ---: | ---: | ---: |
| Shared Key | Raking key | 0.90 | 0.055 | 0.16 |
| Gallery Warm | Gallery softbox | 0.96 | 0.035 | 0.14 |
| Gallery Cool | Cool wall wash，或最终瞄准展台的冷侧光 | 0.76 | 0.045 | 0.17 |
| Bench Warm | Amber work light | 0.95 | 0.035 | 0.15 |
| Bench Cool | Cool fragment fill | 0.72 | 0.045 | 0.17 |

展台、台座和砧块保留 Cast/Receive Shadows，把实体底面贴到相邻承托面。沿用 PC Renderer 已开启的 SSAO（Intensity 0.4、Radius 0.3、Direct Lighting Strength 0.25）补足局部接触。相机采用 SMAA High，开启后处理、关闭动态分辨率。Linux Player 使用 PC 画质、1920 × 1080、Render Scale 1.0、MSAA 1（单采样），沿用 Opaque/Depth Texture。[URP 6000.6 抗锯齿](https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/anti-aliasing)

验收入口仍是 `Assets/Playground/Playground.unity`。F2 后按 Space 看 20 面额币、夹丝和投影一起转动，F1 查五币台面，Tab 切工作台，按 1／2 分别触发单币／五币，查看原币在碎块生成当帧是否一同消失。切回展区查投影恢复。比较帧耗时锁定机位、照明、分辨率、币姿态和 VSync，只切换投影组件，事先预热。
