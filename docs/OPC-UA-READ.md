# OPC UA 单次只读诊断

仅供已获授权的隔离环境。客户端只支持 UA TCP、SecurityPolicy None 和匿名身份。连接没有签名、加密或证书校验，无法验证服务器身份或数据完整性。要求安全通信的设备请保留现有策略，本功能暂不可用。

## 在工作台查看

1. 从「现场工程 → 通信资料」打开当前工程，按[通信台账指南](V5-ALPHA5-COMMUNICATION.md)预览并确认资料。打开窗口、加载台账和变更选中项都不会自行连接。
2. 在已保存版本中选中一条 OPC UA 记录。手工输入已获授权的端点，如 `opc.tcp://主机:4840/路径`，并核对设备与点位。Device 是台账名称，程序不会将其当作地址。禁止输入凭据。端点仅保留在本窗口。
3. 勾选「已获授权，允许匿名明文只读」，点击「读取选中值」「浏览下一级」或「订阅 5 帧」。每次操作新建一个会话，完成后关闭。可用「取消当前任务」中止网络等待。每次调用后或更改选中项、端点时都要重新确认。
4. 读取结果首行显示状态码、实际类型和值。源时间、服务器时间与本地接收时间均为 UTC。缺失时间显示「无」。Bad 值不显示为有效值，Uncertain 需核实。字符串预览至 1024 字符，数组预览前 32 项，浏览列出总数和前 500 项。变更端点或取消选中会清除本次结果。诊断不改原件、台账、工程 Tag 或设备。
5. 需要浏览时可在获授权的资料中为 Objects 文件夹配置 `i=85`，逐级查询需分别选择已入册的节点。浏览不会递归或跳转到另一台服务器。只有连接至明确授权的端点后才能验证实际地址与命名空间。

## 短订阅

「订阅 5 帧」监视选中点位的 Value 属性。一帧指一次 Publish 响应，一帧可能有多条变化，也可能只有保活。最多接收 5 帧，含保活。每次返回立即更新详情，从新到旧显示订阅 ID、序列号、发布时间和各项带质量的样本。订阅值预览最长 128 字符。保活显示下一序列号，不生成样本。若最后一帧仍有待发通知，详情会提示，程序按授权上限结束。

- `CommunicationService.SubscribeOpcUa` 在联网前消费一次确认，核对工程、版本、点位和 NodeId，端点来自手工输入。切换点位、版本、页签或关闭窗口会中断任务。取消或失败清除部分结果，操作完成后须重新勾选。不会将通知写入台账。
- 独立匿名会话请求 [CreateSubscription](https://reference.opcfoundation.org/specs/OPC-10000-4/5.14.2)，发布周期 250 ms、保活 4 周期、寿命 24 周期。[CreateMonitoredItems](https://reference.opcfoundation.org/specs/OPC-10000-4/5.13.2) 请求 Reporting、继承发布周期、队列 16、溢出丢最旧，监视一个属性。实际周期与队列由服务器修订。仅 `nsu=` 地址需读取一次 NamespaceArray。
- 同时只挂一个 [Publish](https://reference.opcfoundation.org/specs/OPC-10000-4/5.14.5)。每帧最多 16 项，检验订阅 ID、ClientHandle、[通知序列](https://reference.opcfoundation.org/specs/OPC-10000-4/5.14.1.1)和确认结果。有重传队列时在下一次请求确认已收到的数据帧。保活不确认、不递增序列号。错序、确认失败、服务器状态变更或未知通知类型会终止本次诊断。不发第六次请求确认末帧。
- 连接、创建（含解析）、每次发布、删除和关闭各限 5 秒。正常结束依次执行 DeleteSubscriptions、[CloseSession(true)](https://reference.opcfoundation.org/specs/OPC-10000-4/5.7.4) 和 CloseSecureChannel。取消、超时或异常时，若创建请求已发且可安全发送，尝试 CloseSession(true) 并关闭 TCP，不等待协议回执。断网时无法保证对端立即释放资源，依赖其协商寿命与会话超时。不会自动重连、补发、轮询读值或续期。

## 进程内接口

- `CommunicationService.ReadOpcUa` 和 `BrowseOpcUa` 按 ProjectContext、版本 ID 和点位 ID 重查当前台账。预览、跨项目、恢复视图和非 OPC UA 点位均不可用。读取返回内存中的 UnifiedTag，带可选 TagId、PointId、版本、地址、端点及读取质量。浏览返回 UaReference 数组。未新增 ECO、模型、自动工作流或远程入口。
- `DeskBox.Integration.OpcUa.OpcUaReadClient` 的 Connect、Read、ReadMany、Browse、Close、Reconnect 均为同步操作，调用线程应在后台，传入 CancellationToken。使用 using 释放资源，显式 Close 可获知关闭失败。State 反映最近一次操作的会话状态，无后台心跳。会话供短时间串行操作使用。服务层默认连接、查询、关闭各有 5 秒上限。一个查询的时限包括所有命名空间解析和分页。断线或超时使会话失效，显式重连创建新通道与会话，不自动重放。
- 支持数字、字符串、GUID、ByteString NodeId。nsu 按当前会话读取 Server_NamespaceArray 后解析，无法解析时停止本次请求。ReadMany 接受 1 至 256 个节点，按请求顺序返回每个 DataValue 的状态。状态码原样保留 32 位。UaException.FromServer 区分服务端错误和本地校验或传输错误。
- 支持常用标量和一维数组，包括数值、布尔、字符串、时间、GUID、ByteString、NodeId、StatusCode、QualifiedName 与 LocalizedText。只显示文本的字段不保留区域设置。时间以 .NET 100 ns 精度表示，消费但不保留皮秒字段。多维和复杂 Variant 返回 Bad_NotSupported。单个数组上限 65536 元素。消息上限 4 MiB、128 块，协商缓冲区上限 64 KiB。Browse 仅向前查分级引用及子类，最多 64 页、每页 256 项、累计响应体 4 MiB，超限报错。
- **BLOCKED** 包括签名、加密、证书身份和信任链、用户名和其他非匿名身份、持续订阅、令牌续期、自动发现和工业实机验收。写入及设备控制在功能范围外，服务白名单拒绝 Write。没有用户开关能解除此限制。

## 本地验收

沿用 [Windows 候选编译参数](../windows-acceptance/build-and-test.ps1)，以 `/target:exe /main:OpcUaAccept` 编译全部 src 文件和 [tools/opcua-accept.cs](../tools/opcua-accept.cs)，使用 .NET Framework 4.8 与 C# 5。直接执行测试程序验证协议和服务。另在隔离交互桌面执行 `opcua-accept.exe --ui <截图.png>` 验证控件，保存普通及窄窗图。服务端只监听本机动态端口，使用合成节点和独立编解码。此专项未加入原 13 组清单。

可另用 [open62541 测试服务](../tools/opcua-subscription-server.c)交叉检查。用 open62541 1.4（启用订阅）编译该 C 程序，在独立进程以空闲端口号为唯一参数运行。确认 READY 指向 127.0.0.1 后执行 `opcua-accept.exe --open62541 <同一端口号>`。合成压力源在本地采样时产生变化，只有读回调。检查正常结束和中途取消后服务端输出 `added=2 removed=2 sessions=0 channels=0 totalSessions=2`，两进程均须退出 0。测试服务器不随产品分发。

协议对照见 OPC Foundation [UA Binary](https://reference.opcfoundation.org/Core/Part6/v105/docs/5.2)、[通道分块](https://reference.opcfoundation.org/Core/Part6/v105/docs/6.7.2)、[DataValue](https://reference.opcfoundation.org/Core/Part6/v105/docs/5.2.2.17) 和 [CreateSession](https://reference.opcfoundation.org/Core/Part4/v105/docs/5.7.2)。
