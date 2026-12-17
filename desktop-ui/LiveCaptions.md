# Windows 实时听译

桌面版 1.5.0 新增本地英语听译。浏览器插件仍为 1.4.0，听译无需插件。

在视频所在屏幕按 `Ctrl + Alt + V`，等浮层显示「听译中」再播放。再次按键关闭。也可以点主窗口底栏「实时听译」。鼠标停在字幕附近可移动字幕、调字号、切换双语或单语、停止采集。在「快捷键」中可以改键，关闭启动预热后首次使用会等待加载。

听译读取默认音频输出设备的混音，其他软件也可能出现在字幕里。切换窗口或最小化主窗口不会停止。语音和译文只在内存中使用。预热只加载模型，只有主动开启听译才启动音频采集。独占播放、受保护的流和独占全屏可能限制采集或显示。

## 构建与核对

1. 按项目说明准备桌面运行库。已有 1.5.0 完整包时，直接合并其中的 `runtime` 到 `desktop-stage/runtime`，保留仓库中的源码。只有旧版本时按下一步补齐。
2. 在 `desktop-stage/runtime/live` 执行 `npm ci --ignore-scripts --no-audit --no-fund`。从 [组件说明](../desktop-stage/runtime/live/NOTICE.txt) 获取 X-ASR 160 ms 模型包，核对 SHA-256 后解压，将 `encoder.int8.onnx` 和 `joiner.int8.onnx` 分别改名为 `encoder.onnx` 和 `joiner.onnx`。连同 `decoder.onnx`、`tokens.txt` 放入同一目录。打包时按 [清单](caption-files.json) 验证模型与运行库。
3. 在项目根目录用 PowerShell 执行 `./desktop-ui/Build.ps1`，再执行 `python desktop-ui/bundle.py`。发布包不包含 QA 程序、样本、日志、用户配置和其他未列入清单的模型。

## 回归测试

在 Windows PowerShell 5.1 中执行以下命令。测试素材由本机的 Microsoft Zira Desktop 语音生成，示例目录应是专用的测试目录。

```powershell
./desktop-ui/Build.ps1 -Test
./desktop-ui/CaptionFixtures.ps1 -Directory ./caption-fixtures
./desktop-stage/qa.exe ./caption-results --direct ./caption-fixtures
```

直接输入测试按实际语速送入五段英文，输出测试字幕和时间点。要测系统混音，可在没有其他声音、可以短暂外放的环境中运行以下命令。回环测试会播放前三句，日志只写时间、字符数与关键词匹配状态。

```powershell
./desktop-stage/qa.exe ./loopback-results --loop ./caption-fixtures
```

测试时关闭其他轻译实例以释放快捷键。时间从样本播放请求开始计算，减去样本开头的静音可估算从开口到首次字幕更新的延迟。识别分块大小、整段离线处理速度和实际字幕显示延迟应分别记录。
