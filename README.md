# GreenLens（青格）2.4

GreenLens 是一个面向 Windows 的离线截图字形候选比对工具。它会分析截图中的网格和可见笔画，为字符给出候选结果，便于人工核对。

识别结果是基于图像证据的估计，不保证还原正确；没有可用笔画或图像质量较差时，结果可能不可靠。请逐字核对候选。

## 下载

- [Windows 单文件版](GreenLens-2.4.exe)
- [便携版 ZIP（含程序和源码）](GreenLens-2.4-Portable.zip)

适用于 Windows 10/11 x64。下载后运行 EXE；便携版需先解压。

## 功能

- 打开、拖入或粘贴截图
- 自动测量或手动调整马赛克网格宽高
- 自动识别底色，也可点选底色
- 使用系统字体，或导入 TTF、OTF、TTC 字体
- 标出参与比对的笔画证据，并查看逐字候选
- 复制候选文字、导出对照图
- 本机离线处理，无需账号

## 回测

仓库附有 2.0、2.1、2.2 的历史回测报告与数据。它们使用不同的合成样本，不能直接合并为统一准确率，也不代表真实截图上的表现。查看 [回测说明与摘要](BACKTEST.md)、[2.0 逐图报告](backtest-2.0-detail.html)、[2.1 网格数据](backtest-2.1-grid.csv)、[2.2 多网格对照](backtest-2.2-multigrid.csv) 和 [54 张合成样本](backtest-2.0-samples.zip)。

## 从源码构建

需要 Windows 和 .NET Framework C# 编译器。运行：

```powershell
.\build.ps1
```

构建结果写入 `dist/GreenLens.exe`。脚本会查找 Windows 自带的 .NET Framework `csc.exe`，并编译仓库根目录下的应用源码。

## 项目文件

```text
Detector.cs、Engine.cs、FontFile.cs、Layout.cs、Raster.cs、Window.cs  C# 源码
green.ico                                                       应用图标
GreenLens-2.4.exe                                               Windows 单文件版
GreenLens-2.4-Portable.zip                                      便携版
build.ps1                                                       本地构建脚本
```

## 许可证

当前仓库未指定开源许可证。
