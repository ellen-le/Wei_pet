# 小唯桌宠

一个在 Windows 桌面上散步的平泽唯桌宠。当前开发快照为 **v1.1**，包含 15 个动作，初版仍在调整中。

## 运行与互动

下载并运行 [小唯桌宠.exe](desktop-pet/小唯桌宠.exe)。程序已内嵌角色图像，运行环境为 Windows 和 .NET Framework 4.8。

- 单击小唯挥手，双击看她俯身、受惊和揉额头。按住拖动可改变她在桌面上的位置。
- 右键打开「和小唯互动」，可以点播越肩回头、背琴包跑步、洋葱擦眼泪等动作。右键菜单也可以设置大小、暂停或退出。
- [动作清单](desktop-pet/小唯动作总览/动作清单.md)列出了全部 15 个动作。每项都有独立文件夹，可查看单独的 MP4 预览和透明动画图集。

## v1.1 动作与参考

散步和背琴包跑步的左右方向各有 24 帧。散步另有起步与收脚姿势。越肩回头有 20 帧，洋葱擦泪有 8 帧，从忍泪到哭出来有 16 帧。

[散步预览](desktop-pet/小唯漫步预览.gif) · [揉额头与擦泪](desktop-pet/揉额头与擦泪预览.gif) · [全部动作](desktop-pet/小唯动作预览.gif)

录屏关键帧按镜头整理，记录原片帧号和时间码。克隆仓库后，可在浏览器中打开逐帧查看页。[查阅索引](desktop-pet/录屏关键帧/查阅索引.md) · [逐帧查看页](desktop-pet/录屏关键帧/逐帧查看.html) · [动作参考手册](desktop-pet/平泽唯动作参考.pdf) · [原画资料书目](Yui_AI_Database/research/k-on-animation-artbooks.md)

## 从源码构建

关闭正在运行的桌宠，在 Windows 仓库根目录执行下列命令。构建脚本会使用系统的 .NET Framework C# 编译器，将素材打包到 EXE。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\desktop-pet\build.ps1
```

窗口与动作逻辑见 [YuiPet.cs](desktop-pet/YuiPet.cs)，发梢动态见 [HairMotion.cs](desktop-pet/HairMotion.cs)，运行素材位于 [assets/yui/anime](assets/yui/anime/)。
