Glaze Status 0.0.1  ·  Windows x64
把 GlazeWM 工作区和当前平铺方向放在 Windows 原生任务栏上。
项目主页 https://github.com/SoraShu/glaze-status

启动
  GlazeStatus.exe                 只运行小工具，自动连接 GlazeWM
  Start-with-GlazeWM.cmd          按现有配置一起启动 GlazeWM 与小工具
  GlazeStatus.exe --demo          本地预览，请先退出已有实例
  GlazeStatus.exe --exit          仅退出小工具

请先安装 GlazeWM。已用 3.10.1 测试。便携版请先完整解压。
独立版自带 .NET 桌面运行时。文件名带 lite 的轻量版需要本机装有 .NET 8 Desktop Runtime x64。
下载运行时可访问 https://dotnet.microsoft.com/download/dotnet/8.0/runtime 选择“运行桌面应用”。
两版功能相同，任选其一。程序无需管理员权限，不会改写 GlazeWM 配置或添加开机启动项。
如果配置的 startup_commands 中包含启动 Zebar 的命令，GlazeWM 仍会执行它。

操作
  单击其他工作区切换，单击当前工作区查看全部。蓝色表示当前，圆点表示有窗口。
  滚轮循环切换工作区。Shift + 单击其他工作区可移入当前窗口。
  方向按钮只显示图标。单击切换方向，上滚设为水平排列，下滚设为垂直排列。
  当前窗口为浮动或全屏时，点击状态按钮可选择恢复平铺。
  右键状态条或托盘图标，调整位置、外观、紧凑模式、隐藏空工作区及暂停管理。
  空间不足时可用托盘图标操作。暂停后也可单击暂停图标恢复。
  退出小工具不会停止 GlazeWM。

设置
  小工具偏好保存在 %LOCALAPPDATA%\GlazeStatus\settings.json。
  工作区列表默认从 %USERPROFILE%\.glzr\glazewm\config.yaml 读取。
  使用自定义配置时，给两个程序设置相同的 GLAZEWM_CONFIG_PATH。
  无法读取配置时只列出已激活的工作区。重载 GlazeWM 配置后自动更新。
  无法连接时可运行 glazewm query monitors 检查服务是否已启动。

Glaze Status 是独立的第三方工具，使用 MIT 许可证。安装包和便携版未做代码签名。
第三方许可见 THIRD-PARTY-NOTICES.txt。GlazeWM 需单独安装。
