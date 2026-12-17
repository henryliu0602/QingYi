<div align="center">
  <img src="QingYi/icons/128.png" width="76" alt="轻译图标">
  <h1>轻译 · QingYi</h1>
  <p><strong>在本机听译英文视频、查单词、读屏幕、看双栏论文，或把整个网页翻成中文。</strong></p>
  <p>Windows 桌面版　 ·　 Chrome / Edge 扩展　 ·　 11 种内置语言　 ·　 无需账号</p>
  <p><a href="https://github.com/henryliu0602/QingYi/releases/download/v1.5.0/QingYi-1.5.0-Windows-x64.zip"><strong>下载 v1.5.0 完整离线包 · Windows x64 · 537 MiB</strong></a></p>
  <p><a href="#start">快速安装</a>　·　<a href="#desktop">桌面取词与读屏</a>　·　<a href="#browser">浏览器翻译</a>　·　<a href="https://github.com/henryliu0602/QingYi/releases/latest">版本与校验</a>　·　<a href="PRIVACY.md">隐私说明</a></p>
</div>

## 英文视频实时双语字幕

<p align="center"><img src="docs/captions.png" width="540" alt="轻译本机听译测试，英文在上，中文在下"></p>

在视频所在屏幕按 **Ctrl + Alt + V** 或点击桌面版底栏「实时听译」，等到显示「听译中」再播放。鼠标靠近字幕可移动、调字号和切换语言。再次按键停止。

即使视频没有字幕，也能在本机识别英语并翻译。首次启动会预热模型，可在「快捷键」里关闭预热。听译只在开启后读取默认播放设备的混音，其他应用的声音也可能出现。无需麦克风，不保存音频或字幕。背景音乐、口音和多人对白可能影响准确度。[使用与构建说明](desktop-ui/LiveCaptions.md)

![轻译把移动机器人导航论文的标题、摘要和引言按原版式翻成中文，左侧为原文，右侧为译文](docs/paper.png)

<p align="center"><sub>双栏论文演示稿 · 左边是英文原页，右边是轻译在本机识别、翻译并排版的结果。点击图片可放大。</sub></p>

**断网也能用。** 完整包自带文字识别、翻译和英语朗读所需的模型。原文、截图和译文在设备上处理，无需 API 密钥。下载程序、添加语言包和打开在线网页本身需要相应的网络连接。

| 想做什么 | 默认快捷键 | 接下来怎么做 |
| --- | --- | --- |
| 英文视频双语字幕 | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>V</kbd> | 桌面版按一次开启，再按停止 |
| 在 WPS、PDF 或桌面应用里查词 | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd> | 开启一次，双击单词或拖选句子。再按关闭 |
| 翻译屏幕、图片或论文 | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Q</kbd> | 框住文字后松手。读论文时可点「并排」 |
| 在 Chrome 或 Edge 里查词 | <kbd>Alt</kbd> + <kbd>S</kbd> | 双击或拖选。点卡片上的「关闭划词」即可停用 |
| 翻译当前网页 | <kbd>Alt</kbd> + <kbd>J</kbd> | 再按一次恢复原文 |

<a id="start"></a>
## 快速安装

1. 在 [Releases](https://github.com/henryliu0602/QingYi/releases/latest) 下载文件名以 **Windows-x64.zip** 结尾的完整包，解压到固定目录。GitHub 自动生成的 Source code 不含模型。
2. **桌面版**　运行 `轻译.exe`，保留旁边的 `runtime` 文件夹。需要 Windows x64 和 .NET Framework 4.8。程序未签名，升级前请退出旧版。
3. **浏览器扩展**　打开 `chrome://extensions` 或 `edge://extensions`，开启「开发者模式」，点「加载已解压的扩展程序」，选择解压后的 **`runtime/src`** 文件夹，再刷新要翻译的网页。两个浏览器分别安装，使用插件时无需启动桌面版。

> 第一次试用可以打开一篇英文网页，按 **Alt + S**，双击一个词。想改键，可在插件的「网页快捷键」或桌面版的「快捷键」中单独设置。

<a id="desktop"></a>
## 桌面取词与读屏

| 能选中的文字 · 自动划词 | 选不中的文字 · 屏幕框选 |
| :--- | :--- |
| 双击 **water**，查看中文、英美音标，点喇叭听本地发音。拖选整句也能翻译。 | 按 **Ctrl + Alt + Q**，框住图片或软件里的外文。译文贴近选区，点「框选」可再选一行。 |
| ![桌面版 water 的中文释义、英音和美音](docs/desktop.png) | ![屏幕框选两行旅行英语，原文下方显示对应中文](docs/screen.png) |

### 读论文时，保留两栏的位置

按 **Ctrl + Alt + Q** 框选一页或完整的一栏。识别到文档布局时，轻译会参考原文的字号与段落位置放置中文。

- **原位阅读**　点击译文暂时查看原文，再点「看译文」切回。原 PDF 不会被改写。
- **左右对照**　左右有一侧能放下同尺寸页面时，点「并排」即可得到页首的对照效果。点「原位」返回。
- **核对细节**　公式、表格、小字号和跨栏长句可能识别有误。可缩小框选范围，或点「译文框」集中阅读。翻页后重新框选。

WPS 无法直接提供选中文字时，自动划词会尝试在本机识别手势附近的蓝色高亮。扫描件、受保护的页面或其他高亮颜色可能无法取词，可改用屏幕框选。

<a id="browser"></a>
## Chrome 与 Edge

### 双击查词，拖选译句

开启 **Alt + S** 后，选择文字并松手即可。中文为主的选区会跳过，在中文网页里单独选中外语词仍可查询。卡片右上角的 × 只关本次结果，底部的「关闭划词」会停用自动弹窗。

<p align="center"><img src="docs/web-lookup.png" width="640" alt="在 Edge 网页中双击 water，卡片显示本机离线、英美音标和关闭划词按钮"></p>

### 一键翻译整页，再按还原

| 英文原页 | 按 Alt + J 后 |
| :---: | :---: |
| ![原始湖边游记网页](docs/web-before.png) | ![同一网页在断网状态下翻成中文，右下方可关闭整页翻译](docs/web-after.png) |

上图来自 **Edge 断网测试**。页面已载入，轻译在本机翻译了标题和两段正文。再按 **Alt + J** 或点「关闭整页翻译」，即可恢复英文。

整页模式也会处理后续加载的普通正文。浏览器内部页面、图片和部分 PDF 阅读器无法注入扩展，可用桌面版读屏。更多操作见[完整使用说明](desktop-ui/Guide.txt)。

## 语言与网络

内置英语、日语、韩语、法语、德语、西班牙语、俄语、意大利语、葡萄牙语、阿拉伯语和越南语。英语直接翻译成简体中文，其他语言经英语转译。短句识别有误时可手选原文语言。

另外 45 种语言按需安装。打开「离线语言包」，搜索语种并点「下载」，保持管理页打开。下载完成后也能离线翻译。扩展不会把待翻译的内容发给模型下载站点。

![文本翻译和语言包管理](docs/text.png)

**目标电脑不方便联网时**，可以在能联网的电脑上用备用助手制作语言包。仅这个助手需要 Node.js 18+ 和 curl。Windows 可双击 `备用语言包下载助手.cmd`。也可以在解压目录打开终端，执行下面的命令来下载泰语包。

```sh
node runtime/src/pack-helper.cjs th
```

把生成的 `QingYi-th.qypack` 复制到目标电脑，再点「离线语言包」里的「导入语言包」。不带参数运行可以查看可选语种。额外语言包和偏好设置分别保存在每个浏览器的本地配置中，换电脑或浏览器时需再次导入或下载。

<details>
<summary>开发者指南 · 桌面版与扩展构建</summary>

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

</details>

## 致谢与第三方许可

轻译使用 [Mozilla Firefox Translations](https://github.com/mozilla/translations) 的模型与 Bergamot 翻译引擎。单词朗读使用 [Misaki](https://github.com/hexgrad/misaki) 的英语发音数据、[Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) 语音模型和 ONNX Runtime Web。上游来源和许可见 [NOTICE](QingYi/vendor/NOTICE.txt)、[词典说明](QingYi/words/MISAKI-NOTICE.txt)、[MPL-2.0](QingYi/vendor/MPL-2.0.txt) 和 [依赖库声明](QingYi/vendor/DEPENDENCIES.txt)。本项目独立于 Mozilla、Google 和 Microsoft。
