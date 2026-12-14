# 现场影像回归样本

仅供 Windows 隔离测试，均为程序合成的小文件。没有拍摄人员、用户资料或现场工程数据。构建产品时不嵌入。

| 文件 | 内容 | 检查 |
| --- | --- | --- |
| `incident-test.mp4` | FFmpeg testsrc2，320×180 H.264，6 秒，12 帧/秒 | 视频轨识别、混合导入、取消、原件校验、本机播放、按键定位、继续、重播及导出 |
| `incident-quicktime.mov` | FFmpeg 纯色 H.264 QuickTime 短片 | MOV 识别和逐字节导出 |
| `incident-camera.heic` | libheif 编码的 64×64 测试图 | 缺少显示解码器时仍能存档并逐字节导出 |

入口见 [证据服务用例](../v5-screenshot-accept.cs) 和 [Windows 原生操作用例](../v5-context-accept.cs)。
