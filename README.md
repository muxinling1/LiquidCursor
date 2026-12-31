# LiquidCursor · 水滴叶片

一套为 Windows 11 设计的透明玻璃鼠标指针。叶片尖端用来定位，卷尾和双层高光勾出轮廓。后台运行时，两颗水珠在叶片旁浮动。忙碌时，七颗水珠环绕旋转。

**[下载全部尺寸](https://github.com/muxinling1/LiquidCursor/releases/latest/download/LiquidLeaf-All.zip)** · [查看发行说明](https://github.com/muxinling1/LiquidCursor/releases/latest)

![水滴叶片的 17 种指针状态，依次展示在蓝色、浅色和深色背景上](assets/Gallery.png)

## 选择尺寸

每个安装包均含 15 个静态指针、2 个动态指针、一份 `Install.inf` 和中文说明。四种尺寸可以同时安装，使用时不需要运行后台程序。

| 尺寸 | Windows 方案名称 | 下载 |
| --- | --- | --- |
| 32 px | Liquid Leaf - 32 px | [32 px 安装包](https://github.com/muxinling1/LiquidCursor/releases/latest/download/LiquidLeaf-32px.zip) |
| 48 px | Liquid Leaf - 48 px | [48 px 安装包](https://github.com/muxinling1/LiquidCursor/releases/latest/download/LiquidLeaf-48px.zip) |
| 64 px | Liquid Leaf - 64 px | [64 px 安装包](https://github.com/muxinling1/LiquidCursor/releases/latest/download/LiquidLeaf-64px.zip) |
| 96 px | Liquid Leaf - 96 px | [96 px 安装包](https://github.com/muxinling1/LiquidCursor/releases/latest/download/LiquidLeaf-96px.zip) |

初次使用可以先试 48 px。实际显示大小会受 Windows 的指针大小和屏幕缩放设置影响。

## 安装和切换

1. 完整解压 ZIP。打开所选尺寸的文件夹，保持 `Install.inf` 与 17 个指针文件放在一起。
2. 右键单击 `Install.inf`，选择 **安装**。如果没有看到安装选项，先点 **显示更多选项**。安装到系统目录需要管理员权限。
3. 按 **Win + R**，输入 `main.cpl`，打开 **指针** 选项卡。如果当前有未保存的自定义组合，先点 **另存为**。
4. 从 **方案** 下拉列表中选择对应的 Liquid Leaf 方案，点击 **应用**。要安装其他尺寸，分别执行对应文件夹中的安装操作。

安装只注册新方案，不自动切换。恢复时，在同一列表中选回之前的方案并应用。若安装时已打开鼠标属性，请关闭后重新打开。

安装程序将文件复制到 `%SystemRoot%\Cursors\LiquidLeaf\<尺寸>px`，在计算机级指针方案列表中新增一个条目。遇到同名文件或方案会跳过，因此重复安装不会覆盖旧内容。可以在 [cursors](cursors/) 查看每份安装文件。

## 验证范围

- 已使用 Windows 原生加载器核对 68 个文件的尺寸和点击热点。两种动画均为 36 帧，周期 1.2 秒，热点固定。
- 四份 INF 已通过 Windows SetupAPI 只读解析，核对了文件路径、顺序和防覆盖标志。尚未在真实系统中执行安装验证。
- 原生版以透明度和预渲染高光表现玻璃质感。实时桌面折射仍在实验阶段，安装包不含实验程序。

## 从仓库重新打包

在 Windows 11 上使用 PowerShell 7，从仓库根目录运行下列命令。脚本读取已提交的原生指针，调用 Windows SetupAPI 解析生成的 INF，并核对 ZIP 内容。此操作不会执行安装。

```powershell
./src/pack-installers.ps1
```

输出在 `src/out/Leaf-Install/`。可用 `Get-FileHash .\LiquidLeaf-All.zip -Algorithm SHA256` 核对下载文件与 [SHA256SUMS.txt](https://github.com/muxinling1/LiquidCursor/releases/latest/download/SHA256SUMS.txt) 中的校验值。重新打包的 ZIP 可能因时间戳不同而具有不同校验值。

## 源码

- [Leaf.cs](src/Leaf.cs) 和 [LeafCollection.cs](src/LeafCollection.cs) 负责叶片轮廓、材质、各状态和动画。[CursorCatalog.cs](src/CursorCatalog.cs) 统一管理尺寸和指针顺序，[CursorExport.cs](src/CursorExport.cs) 与 [GlassSet.cs](src/GlassSet.cs) 负责导出和加载验证。
- 执行 `build-leaf.ps1` 与 `build-collection.ps1` 需要通过 `-Reference` 提供原始 1228 × 800 参考图。该图未随仓库发布。上面的重新打包命令不依赖参考图。
- [src](src/) 还保留了桌面折射、窗口融合和只读状态检测等实验源码，供研究使用。它们与原生安装包独立。
- [构建指南](src/README.md) · [十六轮折射实验](src/Windows%20液态玻璃鼠标指针套装.md) · [跨窗口定位与回退研究](src/GlobalFusion.md)
