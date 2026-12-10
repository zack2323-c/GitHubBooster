using System.Reflection;
using System.Runtime.InteropServices;

// 这些特性会被 csc 写进 exe 的 Win32 版本资源（VERSIONINFO）。
// 安全软件、SmartScreen、资源管理器都会读这段信息：
// 一个公司名/产品名/版权/版本号全空白的 exe，会被当成"来路不明的可执行文件"。
[assembly: AssemblyTitle("GitHub 加速器")]
[assembly: AssemblyDescription("GitHub 下载 / 克隆 / 网页加速桌面工具（新版 UI）")]
[assembly: AssemblyConfiguration("Release")]
[assembly: AssemblyCompany("GitHub Booster Project")]
[assembly: AssemblyProduct("GitHub 加速器")]
[assembly: AssemblyCopyright("Copyright (C) 2026 GitHub Booster Project")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("3.1.19.0")]
[assembly: AssemblyFileVersion("3.1.19.0")]
[assembly: AssemblyInformationalVersion("3.1.19")]
