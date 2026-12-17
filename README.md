<img src="QingYi/icons/128.png" alt="轻译" width="64" align="right">

# 轻译 QingYi

**[下载 Windows x64 完整离线包（406 MiB）](https://github.com/henryliu0602/QingYi/releases/download/v1.4.0/QingYi-1.4.0-Windows-x64.zip)** · [版本与校验文件](https://github.com/henryliu0602/QingYi/releases/latest) · [使用说明](desktop-ui/Guide.txt) · [隐私](PRIVACY.md)

轻译 v1.4.0 将 Windows 桌面版和 Chrome、Edge 扩展放在同一个离线包中。

- 论文截图支持原位翻译和同尺寸并排对照，按段落定位，尽量保留公式、分栏和原图。
- 增强 WPS PDF 跨进程取词和蓝色高亮识别。扫描件或无法划词时可用截图翻译。
- 浏览器跳过中文为主的选区，划词卡片可直接关闭自动划词，整页翻译可随时还原。
- 支持自定义快捷键、英美音标和离线朗读。

下载 **QingYi-1.4.0-Windows-x64.zip** 后完整解压。先退出旧版，再运行轻译.exe。Windows x64 需要 .NET Framework 4.8，程序未签名。安装浏览器插件时加载解压目录中的 `runtime/src`。升级插件后请重新加载并刷新网页。

桌面截图用 Ctrl+Alt+Q，自动划词用 Ctrl+Alt+S。浏览器划词用 Alt+S，整页翻译和还原用 Alt+J。识别效果受清晰度和版式影响，请对照原文核实公式和专业术语。

![桌面取词](docs/desktop.png)

## 语言与网络

内置英语、日语、韩语、法语、德语、西班牙语、俄语、意大利语、葡萄牙语、阿拉伯语和越南语。英语直接翻译成简体中文，其他语言经英语转译。短句识别有误时可手选原文语言。

另外 45 种语言按需安装。打开「离线语言包」，搜索语种并点「下载」，保持管理页打开。下载完成后也能离线翻译。扩展不会把待翻译的内容发给模型下载站点。

![文本翻译和语言包管理](docs/text.png)

**目标电脑不方便联网时**，可以在能联网的电脑上用备用助手制作语言包。仅这个助手需要 Node.js 18+ 和 curl。Windows 可双击 `备用语言包下载助手.cmd`。也可以在解压目录打开终端，执行下面的命令来下载泰语包。

```sh
node QingYi/pack-helper.cjs th
```

把生成的 `QingYi-th.qypack` 复制到目标电脑，再点「离线语言包」里的「导入语言包」。不带参数运行可以查看可选语种。额外语言包和偏好设置分别保存在每个浏览器的本地配置中，换电脑或浏览器时需再次导入或下载。

## 桌面版开发

将已校验的完整离线包中的 runtime 合并到 desktop-stage/runtime，保留仓库中的同名源码。将 QingYi 目录内容复制到 desktop-stage/runtime/src。运行 PowerShell 脚本 `./desktop-ui/Build.ps1` 生成桌面程序，加 `-Test` 可编译测试程序。用 `node desktop-ui/browser-check.cjs QingYi` 测试插件。OCR 组件说明见 [NOTICE](desktop-stage/runtime/ocr/NOTICE.txt)。

## 浏览器扩展构建


模型和 WebAssembly 二进制随正式 ZIP 发布。仓库内的 [模型清单](QingYi/catalog.json) 和 [引擎记录](tools/wasm.json) 固定了原始下载地址和 SHA-256。

需要 Python 3.10+、Node.js 20+ 和 curl。使用 Python 3.10 至 3.13 联网构建时还需 zstd 命令行工具。Python 3.14 内置解压支持，无需安装 pip 或 npm 依赖。

```sh
python tools/build.py
```

脚本获取内置翻译模型、英美语音和运行库，从固定版本的 Misaki 数据生成英语词典。完成校验后，脚本会测试全部 11 种语言的翻译，并把 ZIP 和校验文件写入 `dist/`。如已有同版本的完整安装包，也可从解压目录完全离线构建或单独运行测试。

```sh
python tools/build.py --from-dir "/path/to/QingYi"
node tests/smoke.cjs "/path/to/QingYi"
```

## 致谢与第三方许可

轻译使用 [Mozilla Firefox Translations](https://github.com/mozilla/translations) 的模型与 Bergamot 翻译引擎。单词朗读使用 [Misaki](https://github.com/hexgrad/misaki) 的英语发音数据、[Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) 语音模型和 ONNX Runtime Web。上游来源和许可见 [NOTICE](QingYi/vendor/NOTICE.txt)、[词典说明](QingYi/words/MISAKI-NOTICE.txt)、[MPL-2.0](QingYi/vendor/MPL-2.0.txt) 和 [依赖库声明](QingYi/vendor/DEPENDENCIES.txt)。本项目独立于 Mozilla、Google 和 Microsoft。
