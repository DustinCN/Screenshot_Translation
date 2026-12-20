# 截译 · Windows 截图翻译

按 **Ctrl + Alt + Q** 框选屏幕文字，在选区内单击一次，就能在旁边看到原文和译文。默认自动识别语言，翻译为简体中文。

**[下载 Windows x64 版](https://github.com/DustinCN/Screenshot_Translation/releases/latest/download/SnipTranslate-win-x64.zip)**　 · 　[版本记录](https://github.com/DustinCN/Screenshot_Translation/releases)　 · 　[使用说明和编译步骤](使用说明.md)

<p>
  <img src="docs/home.png" alt="截译主窗口，显示全局快捷键和翻译方向" width="45%" align="top">
  <img src="docs/result.png" alt="译文和可编辑原文的示例" width="45%" align="top">
</p>

## 快速开始

解压下载的 ZIP，双击 **截译.exe**。压缩包内已包含 .NET 运行时和文字识别模型。

| 操作 | 功能 |
| --- | --- |
| Ctrl + Alt + Q | 全局唤起截图，可在主窗口更改 |
| 左键拖动后松开 | 锁定选区，也可以依次点击两个对角 |
| 单击框内或按 Enter | 确认并开始翻译 |
| 重新拖动 | 调整选取范围 |
| 右键或 Esc | 取消框选 |
| 编辑原文后按 Ctrl + Enter | 重新翻译 |

关闭主窗口后程序留在系统托盘。单击托盘图标可以打开设置，右键菜单可以退出程序。

## 识别与隐私

- 使用 [SimdPaddleOCR](https://github.com/sdcb/SimdPaddleOCR) 在本机识别选区内的文字。已用英语、日语、法语、韩语、俄语和德语样本测试。短句识别有误时，可以手动选择原文语言。
- 截图不上传，程序不保存截图或翻译历史。确认后会将识别出的文字发送至 Google 翻译，重新翻译时会发送编辑后的文字。请避免选取敏感信息。
- 翻译依赖网络和 Google 网页翻译接口。连接失败时仍可以复制原文，稍后重试。

## 开发

项目使用 C#、WPF 和 Windows Forms。Windows x64 上安装 .NET 10 SDK 后，可以在项目根目录执行以下命令。

```powershell
dotnet run --project src -c Release
dotnet run --project tests -c Release
```

详见 [构建和测试步骤](使用说明.md#源码与验证) 与 [第三方许可](licenses/)。
