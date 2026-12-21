# 截译 · Windows 截图翻译

按 **Ctrl + Alt + Q** 框选屏幕文字，在选区内单击一次，就能在旁边看到原文和译文。默认自动识别语言，翻译为简体中文。

**[下载 Windows x64 版](https://github.com/DustinCN/Screenshot_Translation/releases/latest/download/SnipTranslate-win-x64.zip)**　 · 　[版本记录](https://github.com/DustinCN/Screenshot_Translation/releases)　 · 　[使用说明和编译步骤](使用说明.md)

<p>
  <img src="docs/home.png" alt="截译主窗口，显示全局快捷键和翻译方向" width="45%" align="top">
  <img src="docs/result.png" alt="本地 AI 自动判断游戏场景并在选区旁显示译文" width="45%" align="top">
</p>

## 快速开始

1. 下载并解压 **SnipTranslate-win-x64.zip**。程序包包含运行时和文字识别组件，AI 翻译模型单独下载。
2. **本地 AI** 默认开启。从 [ModelScope](https://www.modelscope.cn/models/unsloth/Qwen3-4B-Instruct-2507-GGUF/resolve/master/Qwen3-4B-Instruct-2507-Q4_K_M.gguf) 或 [Hugging Face](https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF/resolve/a06e946bb6b655725eafa393f4a9745d460374c9/Qwen3-4B-Instruct-2507-Q4_K_M.gguf) 任选一处下载模型（约 2.5 GB），放入解压后的 `models` 文件夹，保留文件名 `Qwen3-4B-Instruct-2507-Q4_K_M.gguf`。已有此模型可直接复用，详见[模型文件和校验值](使用说明.md#模型文件)。
3. 双击 **截译.exe**。如只使用 **Google 在线**，可跳过第 2 步，启动后在主窗口切换模式。

从旧版升级时，先在系统托盘中退出截译。替换程序后，原有的快捷键和语言设置会保留。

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
- **本地 AI** 通过 [LLamaSharp](https://github.com/SciSharp/LLamaSharp) 和 [llama.cpp](https://github.com/ggml-org/llama.cpp) 运行 [Qwen3-4B-Instruct-2507](https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF)，自动判断本次选区的场景，可在结果中手动切换场景重译。文字和截图留在本机，失败时不会自动联网。
- **Google 在线** 将识别或修改后的文字发给 Google 翻译，不上传截图。两种模式都不保存翻译历史。

## 开发

项目使用 C#、WPF 和 Windows Forms。Windows x64 上安装 .NET 10 SDK 后，可以在项目根目录执行以下命令。

```powershell
dotnet run --project src -c Release
dotnet run --project tests -c Release
```

详见 [构建和测试步骤](使用说明.md#源码与验证) 与 [第三方许可](licenses/)。
