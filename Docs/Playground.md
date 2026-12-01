# Playground

在 Unity 打开 `Assets/Playground/Playground.unity`，将 Game 视图设为 16:9，点击 Play 后把焦点放在 Game 视图。场景默认展示 1、5、10、20、160 五枚夹丝玻璃币。

| 按键 | 演示 |
| --- | --- |
| F1 | 玻璃币总览 |
| F2 / F3 / F4 | 20 面额正面、背面和近侧面 |
| Space（玻璃币视图） | 开始转动 20 面额，再按恢复观察姿态 |
| Tab | 在当前玻璃币机位和破碎工作台之间切换 |
| 1 / Space（破碎视图） | 发射单枚玻璃币 |
| 2 | 同时发射五枚玻璃币 |
| 3 | 用击打球撞击厚陶瓷试块 |
| 4 | 重复撞击玻璃币的同一区域 |

从玻璃币视图直接按 `1` 至 `4` 也会切到工作台并运行对应演示。工作台保留撞点标记、替换次数和碎块计数。该场景通过编辑器直接进入，或用 `Tools > Coin > Build Linux Runtime Fracture Playground` 构建单场景 Player。

## 灯光与后处理

- `Assets/Playground/Stage/Playground Lighting Rig.prefab` 包含共享斜向主光、两区各自的暖光与低饱和冷补光，以及全局 Volume。灯位相对场景原点布置。工作台在原点，玻璃币展区在 X = 24。
- `Assets/Playground/Stage/Playground Grade.asset` 使用 Neutral 色调映射、固定曝光 +0.04 EV、对比度 +8、饱和度 −4。Bloom 阈值为 1.25，强度为 0.11，输入亮度上限为 3。五个机位均启用后处理、Opaque Texture 和 Depth Texture。
- 玻璃币沿用 DEA-569 的网格和材质。侧光、工作室反射和不透明明暗条板分别提供高光、轮廓和折射参照。展区币坯使用只投影的网格，在连续展台上补足接触阴影。工作台使用 DEA-570 的 `Fracture Demo.prefab`，场景实例绑定工作台相机并覆写台面、砧块外观和投影设置。暖光照亮砧块，冷补光覆盖碎块的主要运动范围。
- 复用时将 Rig 实例置于合适的位置，按展品和板面重瞄区内聚光灯。用场景 Lighting 的 `Sun Source` 指向 `Raking key`，Environment Reflections 指向 `Studio Reflections.cubemap`，反射强度沿用 0.55。相机启用 Post Processing，并让 Volume Mask 包含 `Default`。

静帧导出见 [夹丝玻璃演示](WiredFrostedGlass.md)。破碎组件的接入、自动检查和历史性能数据见 [运行时破碎演示](RuntimeFracture.md)。
