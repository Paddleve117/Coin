# Playground 展台与钢砧资产

DEA-581 复用 DEA-571 画质样片和花岗岩复测包。基于 PR #6 合并提交 `ff82df8cd7dc92d45d1a9ece542327e2692b3765` 对应的项目内容制作。

`DisplayProps.blend` 含八个可编辑场景，每个场景导出一个模型。贴图使用相对路径。保存编辑后的源文件后，用 Blender 5.2 重导相邻 `Models/` 下的 FBX，保留现有 `.meta`。

```bash
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python ExportDisplayProps.py
```

源文件以米建模。Unity 中 1 单位为 1 m，+Y 朝上，+Z 为台座背面。FBX 使用文件单位并导入源法线和切线。钢砧铜面朝 −Z，根原点位于钢砧主体中心。展台 Prefab 的金属收边为独立网格部件。

## 接入样片位置

表中是区域原点下的 Unity 本地坐标与石身顶高。展区在统一 Playground 中的区域原点为 X = 24。复现样片币位时，币根采用同一 X/Z，按表中倍率与偏航摆放后，将币坯渲染边界的最低点放在石身顶部上方 0.005 m。

| Prefab | 本地位置 (X, Y, Z) | 石身顶高 | 相对基线币缩放 | 币偏航 |
| --- | --- | --- | --- | --- |
| Gallery Platform | (0, 0, 0.35) | 0.135 m（大台面） | — | — |
| Plinth 1 | (−2.04, 0.13, 0.55) | 0.240 m | 0.76 | −1° |
| Plinth 5 | (−1.07, 0.13, 0.03) | 0.300 m | 0.88 | −5° |
| Plinth 10 | (1.82, 0.13, 0.17) | 0.290 m | 0.86 | −16° |
| Plinth 20 | (0.12, 0.13, −0.42) | 0.435 m | 1.19 | −8° |
| Plinth 160 | (1.00, 0.13, 0.92) | 0.340 m | 0.87 | −11° |

工作台原点下放置 `Bench Support`，将 `Honed Slate.mat` 和 `Recessed Black.mat` 分别赋给已有 `Workbench` 和 `Anvil base` 的渲染器。将五个 `Steel Anvil` 以单位缩放放到对应 `Anvil 1–5` 的平移位置，关闭原砧块图形和场景的旧撞击装饰片。现有砧块的缩放为碰撞体尺寸，接入时应避开对它的缩放继承。钢砧主体为 1.24 m × 0.94 m × 0.42 m，铜面的最前点比原砧块碰撞面朝 −Z 多出 0.0375 m，沿用样片摆法。Prefab 只提供渲染组件，正式碰撞面与撞点表现由父单验证。

## 材质与 UV

全部材质使用项目现有的 URP Lit。石板与拉丝金属的 256 × 256 图由 DEA-571 样片程序纹理原参数烘出，底色为 sRGB，法线为线性切线空间 +Y，金属度和光滑度用材质标量。两颗钢砧面板紧固件的倒角收至 0.0039 m，适配 0.008 m 厚度。

20 面额的花岗岩石身半径 0.5841 m、高 0.305 m。侧壁 U 沿圆周走 10 次，V 沿高度走 0.8472 次，顶底按物理尺度平面映射。重导脚本依据 Blender 网格的 `Cylindrical Side` 面属性输出侧壁的周向切线，保持背面接缝两端的切线方向一致。其余四档台座沿用样片的深灰石板。

花岗岩三张运行时图位于 `Textures/`，独立粗糙度图和源图重导说明在 `Source~/HonedGranite/`。四张 1024 × 1024 图全部保持美术提交 `a5bb253f143fac837ecf33d0fcab329785ec5357` 的内容与 0.36 m 标称平铺。底色为 sRGB，法线为线性 +Y，Metallic/Smoothness 为线性 RGBA，RGB 为 0，A 为 1 − Roughness。素材作者为 Charlotte Baglioni，原素材与衍生图沿用 CC0。[Poly Haven Granite Tile](https://polyhaven.com/a/granite_tile) · [CC0 许可](https://polyhaven.com/license)

## Unity 资产 GUID

模型位于 `Models/<名称>.fbx`，可实例化 Prefab 位于 `Prefabs/<名称>.prefab`。

| 名称 | FBX GUID | Prefab GUID |
| --- | --- | --- |
| Gallery Platform | `6d76d00883c8b11cd80fc55a58d08618` | `1ad4218d92fff0a1ba6697cdc7b178b7` |
| Plinth 1 | `9a9f0ba6b82c7d774a889453defac84f` | `be7c75e3bb20c7ec8ae705aeb5a1d224` |
| Plinth 5 | `a8ccb3d42e57ab3c6a4e9aa0019db6f4` | `2f00c432e528cf517be23083b6619de3` |
| Plinth 10 | `46d7c1916572610d89b9169ae1ab3083` | `0a31c226a89904c6daea43946c405733` |
| Plinth 20 | `e674ca1907f34ff20a35343d81b7f5eb` | `7ce6cfcc45e0f974ab3e9e803d93a359` |
| Plinth 160 | `7271e02c7a4b343ac824f56031bd9a32` | `ecd0f49f026dab1af9c559e24c03e817` |
| Bench Support | `5faf1dad344b5fce19fc95aaad92e55d` | `1d477e06a684ce8cdbddcdc6050e5e4a` |
| Steel Anvil | `be317acd8f872acce9b39698a30dbd89` | `ba160c0b7fec1ee4988927e198d3bd39` |

`Source~` 由 Unity 排除在导入范围之外，Blender 源文件没有 Unity GUID。

## 自检

Blender 5.2.2 重开源文件并回读全部 8 个 FBX。Unity 6000.6.11f1 在 Linux Vulkan 上实例化全部 8 个 Prefab，确认 30 个渲染部件的 FBX、URP Lit 和材质引用。20 面额台座在 +Z 背缝的 6 组采样点读取到一致的法线、切线和手性。1920 × 1080、SMAA High 的预览采用 DEA-571 机位和照明，背缝向前转 150° 后未见明显缝线。钢砧极近景可见原样片拉丝纹理的平铺分界。正式场景的玩法、碰撞和 Linux Player 性能由父单验证。
