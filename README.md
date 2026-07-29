# USB 远程重定向

本仓库包含两块内容：

| 轨 | 内容 | 连通形态 | 用途 |
|----|------|----------|------|
| **文档**（`docs/`） | USB/IP、中继透传、会话编排与设备指纹等原理剖析 | 生产规划：**设备端 → 中继转发 → 使用端**（亦对比直连） | 理解为何要中继、如何透传、如何认设备 |
| **Demo**（`demo/`） | Windows 可运行最小流程 | **直连**：使用端直接连设备端 | 仅演示 bind / attach 与工具链同代；**不适合** NAT 后生产 |

仓库文档包含演示版代码和生产中继剖析。协议层两边共用；中继、占用编排、指纹属于文档中的生产模式，当前 演示版 未落地。

---

## 仓库结构

```text
.
├── docs/                  # 原理剖析（中文）
│   ├── 00-阅读指南与文档地图.md
│   ├── 01-场景与解决方案全景.md
│   ├── 02-USBIP技术原理剖析.md
│   ├── 03-中继服务透传剖析.md
│   ├── 04-会话编排与设备身份.md
│   ├── 05-技术应用与工程权衡.md
│   └── USB远程重定向分享.pptx
└── demo/                  # .NET 6 Windows Demo
    ├── UsbIpDemo.slnx
    ├── EdgeNodeDemo/      # 设备端（边缘节点）：list / bind / unbind
    ├── ClientDemo/        # 使用端（业务端）：attach / detach
    ├── DemoCommon/        # 控制台宿主、进程与日志
    └── UsbIpShared/       # 驱动安装、兼容矩阵；另含未接线的中继相关骨架
```

---

## 文档怎么读

建议按编号顺序阅读，入口见 [`docs/00-阅读指南与文档地图.md`](docs/00-阅读指南与文档地图.md)。

| 文档 | 内容 |
|------|------|
| `00` | 术语、NAT 常识、日常命令 ↔ 线协议对照 |
| `01` | 问题域、与 RDP/VM 透传等方案的边界、分层全景 |
| `02` | **核心**：Stub / VHCI、URB 路径、Windows 代际兼容 |
| `03` | **核心**：反向隧道、控制面/数据面、透明字节桥 |
| `04` | 共享/占用状态机、指纹与 BusId 分工 |
| `05` | 应用场景与工程权衡 |

文档定位是**原理剖析**，不是产品配置手册或 API 说明。建议精读 `02`、`03`；双轨说明见 [`docs/00`](docs/00-阅读指南与文档地图.md)。

---

## 演示版 能做什么

在 **两台可互通的 Windows** 上：

1. **EdgeNodeDemo（设备端）**：准备 USB/IP 导出环境 → 列出本机 USB → 按 `busid` 执行 `bind` 共享。
2. **ClientDemo（使用端）**：按导出端类型选择兼容导入工具 → 输入设备端 IP + `busid` → 直接 `attach`，本机出现「像本地插入」的设备。

拓扑是**直连**（使用端主动连设备端默认 USB/IP 端口 `3240`），对应文档中的「直连拓扑」，**不覆盖** NAT 后反向隧道场景。

### 角色对照

| 文档用语 | Demo 用语 | 工程 |
|----------|-----------|------|
| 设备端 | 边缘节点 | `EdgeNodeDemo` |
| 使用端 | 业务端 | `ClientDemo` |

### 环境要求

- Windows（Win7～Win11 分支逻辑均有；具体后端随系统自动或手动选择）
- [.NET 6 SDK](https://dotnet.microsoft.com/download/dotnet/6.0)（目标框架 `net6.0`）
- **管理员权限**运行（`app.manifest` 要求 `requireAdministrator`）
- 两机网络互通；防火墙放行设备端 **TCP 3240**
- 首次运行可能安装驱动 / MSI、开启 testsigning，并提示**重启**（退出码 `3010`）

### 导出 / 导入兼容（务必同代）

| 设备端导出后端 | 典型系统 | 使用端导入工具（Client 内按选择自动匹配） |
|----------------|----------|------------------------------------------|
| usbip-win-stub v0.1.0 | Win7 | usbip-win-vhci v0.1.0 |
| usbip-win-stub v0.3.5 | Win8 / 旧 Win10 | usbip-win-vhci v0.3.5 |
| usbipd-win | Win10 1809+ | usbip-win2 或 vhci v0.3.5（视导入端系统而定） |

ClientDemo 启动时需**手动选择**与 Edge 实际导出后端一致的类型；选错会导致 list/attach 失败。中继无法代为翻译协议代际。

### 构建与运行

```powershell
cd demo
dotnet build UsbIpDemo.slnx -c Release

# 设备端（插着 USB 的机器，管理员）
dotnet run --project EdgeNodeDemo -c Release

# 使用端（需要用 USB 的机器，管理员）
dotnet run --project ClientDemo -c Release
```

建议操作顺序：

1. 在设备端运行 `EdgeNodeDemo`，确认设备列表，输入 `busid` 完成共享，保持窗口等待。
2. 在使用端运行 `ClientDemo`，选择与设备端一致的导出类型，输入设备端 IP 与 `busid`，回车开始 attach。
3. 验证本机设备管理器 / 业务软件是否识别到设备。
4. 使用端按任意键 detach；设备端按任意键 unbind。

日志默认写在程序目录下：`logs\{AppName}-yyyyMMdd.log`。

也可发布后运行：

```powershell
dotnet publish EdgeNodeDemo -c Release -o publish\EdgeNodeDemo
dotnet publish ClientDemo -c Release -o publish\ClientDemo
```

---

## 设计要点（与文档一致的结论）

1. 远程搬运的是 **Host 侧 URB**，不是应用结果或截图。
2. 功能驱动跑在**使用端**；设备端导出 Stub，不跑业务功能驱动。
3. 若存在中继，正确姿势是 **不解析的透明字节桥**（Demo 当前未演示）。
4. **指纹 ≠ BusId**：业务认设备用指纹；当次 import 选口用 BusId。
5. **导出 Stub 与导入 VHCI 必须同代对齐**。

---

## 第三方组件说明

项目 在 `tools/` 下捆绑了 Windows USB/IP 相关二进制（stub/vhci、usbip-win2、usbipd-win MSI 等），体积较大。部分路径（如 Win7 测试签名包）要求安装测试证书并开启 `testsigning`，详见各工具目录内说明文件。

上传 GitHub 前请自行确认：

- 第三方许可与再分发条款是否允许公开托管
- 是否改用 Git LFS / Release 附件存放大二进制，而不是全部进主分支

---

## License

暂未指定开源许可证。公开仓库前请自行补充 `LICENSE` 及第三方 NOTICE。
