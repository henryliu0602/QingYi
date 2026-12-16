<img src="QingYi/icons/128.png" alt="轻译" width="64" align="right">

# 轻译 QingYi

在 Chrome 和 Edge 里长按英文单词，查看音标、听英音和美音、读中文译文。也可以一键翻译整页，再按一次恢复原文。内置 11 种语言，翻译和朗读均可离线使用。

**[下载 v1.2.1 离线包](https://github.com/henryliu0602/QingYi/releases/download/v1.2.1/QingYi-1.2.1-offline.zip)** · [试听英美发音](https://github.com/henryliu0602/QingYi/releases/download/v1.2.1/QingYi-1.2.1-pronunciation.wav) · [所有版本与校验文件](https://github.com/henryliu0602/QingYi/releases) · [隐私与权限](PRIVACY.md)

> 请下载 **QingYi-1.2.1-offline.zip**（约 357 MiB，解压后约 542 MiB）。绿色 Code 按钮和 Release 下的 Source code 提供开发源码，需另行构建才能使用。

| 英语单词与发音 | 整页翻译与恢复 |
| --- | --- |
| ![water 的英美音标、播放按钮和中文释义](docs/word.png) | ![一键将多语种示例页翻成中文](docs/whole.png) |

## 听一个单词的两种读音

在普通网页上选中 `water` 或 `tomato`，按 **Alt + S**。点击「英音」「美音」或相应音标播放，再点一次停止。首次合成可能需要几秒钟。v1.2.1 使用 Lewis 英式男声和 Heart 美式女声，英音按正常语速朗读。[试听新旧英音对比](https://github.com/henryliu0602/QingYi/releases/download/v1.2.1/QingYi-1.2.1-UK-comparison.wav)中，每个词先读旧版，再读新版。

仅选中一个英文单词时显示发音区。若语言识别有误，在浮窗顶部选「英语」。部分生僻词可能缺少音标或某一口音，多音词默认使用常见读音。缺少读音时会尝试匹配本机对应口音的系统语音。

**已有旧版**　完整解压新包，把原位置的 `QingYi` 文件夹换成新版。到扩展管理页重新加载轻译，刷新打开的网页。两个浏览器分别操作一次，无需卸载。

## 在新电脑上安装

1. 将完整 ZIP 复制到目标电脑，**完整解压到一个长期保留的位置**。双击里面的 `轻译-安装与使用.html`，可以复制该电脑上的实际安装路径。
2. 在桌面版 Chrome 地址栏输入 `chrome://extensions/`，Edge 用 `edge://extensions/`。打开开发者模式，点击「加载已解压的扩展程序」或「加载解压缩的扩展」。
3. 选中和说明文件并排的 **QingYi** 文件夹。正确的文件夹里能直接看到 `manifest.json`。安装后请保留这个目录。若两个浏览器都要用，在各自的扩展管理页加载同一个文件夹。
4. 刷新原先打开的网页。点工具栏的扩展图标找到轻译，可以把它固定到工具栏。

适用于支持 Manifest V3 和本地加载扩展的桌面版 Chrome 或 Edge，清单要求 Chromium 116 或更高版本。新版已在 Windows 的 Edge 上验证断网朗读。macOS、Linux 使用相同的扩展文件，尚未在这两个系统上实机验证。受单位策略管理的浏览器可能禁止加载本地扩展。

<img src="docs/menu.png" alt="轻译菜单" width="288" align="right">

## 阅读与翻译

| 我想做什么 | 操作 |
| --- | --- |
| 看一句话的意思 | 按住左键拖选，停留约半秒。也可以先选好，再在选区内长按。按 Esc 收起 |
| 翻译选区 | 选中文字后按 **Alt + S**，或使用右键菜单 |
| 翻译整页 | 按 **Alt + J**，再按一次恢复原文。也可以点击菜单里的「翻译整页」 |
| 翻译复制来的文字 | 点菜单第三项「文本翻译」，粘贴后按 **Ctrl + Enter**。单次最多 5,000 字符 |

快捷键冲突时，可直接点菜单按钮，或在 `chrome://extensions/shortcuts` 和 `edge://extensions/shortcuts` 重新分配。Mac 上 Alt 对应 Option，文本翻译也支持 ⌘ + Enter。

<br clear="right">

**试一试**　到「文本翻译」中输入 `Where is the nearest train station?`，应看到「最近的火车站在哪里？」。

## 语言与网络

内置英语、日语、韩语、法语、德语、西班牙语、俄语、意大利语、葡萄牙语、阿拉伯语和越南语。英语直接翻译成简体中文，其他语言经英语转译。短句识别有误时可手选原文语言。

另外 45 种语言按需安装。打开「离线语言包」，搜索语种并点「下载」，保持管理页打开。下载完成后也能离线翻译。扩展不会把待翻译的内容发给模型下载站点。

![文本翻译和语言包管理](docs/text.png)

**目标电脑不方便联网时**，可以在能联网的电脑上用备用助手制作语言包。仅这个助手需要 Node.js 18+ 和 curl。Windows 可双击 `备用语言包下载助手.cmd`。也可以在解压目录打开终端，执行下面的命令来下载泰语包。

```sh
node QingYi/pack-helper.cjs th
```

把生成的 `QingYi-th.qypack` 复制到目标电脑，再点「离线语言包」里的「导入语言包」。不带参数运行可以查看可选语种。额外语言包和偏好设置分别保存在每个浏览器的本地配置中，换电脑或浏览器时需再次导入或下载。

## 使用边界

- 整页翻译处理普通网页的可见正文和后续加载的文字，跳过输入框、代码等区域。嵌套框架、特殊网页组件、图片或扫描件里的文字不在整页翻译范围内。
- 浏览器内置 PDF 阅读器、内部页面和扩展商店等受限页面可复制文字到「文本翻译」。本地 HTML 需自行在扩展详情页允许访问文件网址。
- 首次翻译和切换语言要加载模型。长页面需要更多时间和内存。翻译可能有误，请对照原文核实重要内容。

## 从源码构建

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
