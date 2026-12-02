## Linux Player 入口

Unity Editor 6000.6.11f1，Standalone Linux x86_64。在独立 worktree 打开 `Assets/Scenes/Menu.unity`，或使用下面的命令构建 Player。

```sh
unity build . --target StandaloneLinux64 --output "$PWD/Builds/Lan/Coin.x86_64"
```

在两个 Player 中打开「多人游戏」。房主点「创建服务器」，填写名称和总人数，需要时开启密码。房主进入大厅后，访客可点带锁图标的整条房间记录，或通过「直接连接」输入房主的 IPv4 和端口 `38384`。UDP `38383` 用于局域网发现，搜索结果从收到的广播响应取路由。同一台机器运行时，手输该机 LAN 地址即可复现跨进程连接。

房主和访客均先以旁观身份进入大厅。点空位申请入座，点自己的色块换色，使用「退出座位」离座。全员可发送聊天。两座有人时由房主点「开始双币样例」，两名座位玩家分别点「弹出硬币」，结束后点「返回大厅」。房主点「关闭服务器」，所有访客会返回列表。

## 会话与传输

- `LanDiscovery` 发 IPv4 子网广播查询，服务端仅回复房间实例、名称、人数、端口和密码开关。目录按实例合并，3 秒失效。列表和直连都生成 `JoinTarget`，由 `JoinAdapters` 根据键打开可替换的 `ILanLink`，并使用同一个 `LobbyClient`。
- 包清单和锁定文件使用 Unity Transport `6.6.0`。连接、UDP 可靠排序、重传和分片交给 Unity Transport。当前控制消息与双币确认帧共用可靠管线。其他目录或邀请入口可注册自己的链接适配器，服从同一会话协议。
- `LobbyAuthority` 按实际连接的房间设置决定是否验密，广播提供的信息不参与准入。带密房间使用每连接的一次性挑战和 PBKDF2-SHA256 派生的 HMAC。广播和报文中没有明文密码。当前 LAN 信任模型下，传输不加密，也不独立验证房主身份。房间密码以外的会话消息以明文传输。
- `Server.unity` 只在房主机器叠加加载。房主玩家使用同一客户端会话。服务器在 Unity 主线程按收到的请求裁决成员、座位和颜色，快照携带单调修订，聊天由服务端按处理顺序广播。同一成员的重复请求号不会执行两次。取消丢弃客户端当前连接，服务端断连时回收成员和座位。
- 测试邀请传输在 `Assets/Tests/Protocol/LanAdapterProbe.cs`，使用不透明邀请路由、内存链接和同一个 `LobbyAuthority`。生产项目当前包含 LAN 和直连入口。

## 双币同步与复验

`CoinWorld` 使用独立的 3D PhysicsScene，每步固定 1/60 秒。服务器维护样例轮次和当前帧，按座位顺序在对应帧施加输入，每个座位只接受一次。确认水位落后 72 帧（1.2 秒），为访客收到开局和可靠重传留出时间。输入最多可领先服务器 24 帧。窗口内的迟到输入会恢复目标前一帧并重放，已经确认的帧不会改写。服务器将最多四帧的完整状态合批可靠发送。客户端在点击当帧立即推进本地输入，收到确认帧逐帧校验，分歧时应用权威帧并重放仍待确认的本地输入。

哈希包含 tick、截至当帧已生效的命令号、每枚币的位置、姿态、线速度、角速度和休眠状态，以及币对接触的阶段、采样点、法线和冲量。序列化使用小端 float32，统一四元数符号和负零。首次分歧保存校正前预测状态和服务器原始状态。样例的复验目标是实际接触、保留预测分歧以及最终采用权威状态收敛。PhysX 内部求解器缓存未纳入快照，本次范围为 Linux x86_64、同机独立进程。

`-coinTrialTrace` 输出命令发送队列、服务端接收和裁决、逐确认帧哈希与重放。`-coinTrialImpair` 为访客侧的 Unity Transport 模拟器参数，发送与接收各为 55 毫秒、抖动 ±13 毫秒、每 9 个包丢 1 个、种子 583。脚本由 X11 向实际按钮输入，并保留截图、日志和可选录像。

```sh
unity run . --no-tail -- -nographics -executeMethod Coin.Menu.Lan.LanAdapterProbe.Verify
LP_NUM_THREADS=3 python3 Tools/verify_lan.py Builds/Lan/Coin.x86_64 Logs/lan-first
LP_NUM_THREADS=3 python3 Tools/verify_lan.py Builds/Lan/Coin.x86_64 Logs/lan-lobby --scenario lobby --address 192.168.0.104:38384
LP_NUM_THREADS=3 python3 Tools/verify_lan.py Builds/Lan/Coin.x86_64 Logs/lan-normal --scenario coins --address 192.168.0.104:38384 --video
LP_NUM_THREADS=3 python3 Tools/verify_lan.py Builds/Lan/Coin.x86_64 Logs/lan-impaired --scenario impaired --via-list --video
```

将示例中的地址换成测试机 LAN 地址。脚本使用 Python 3、Xvfb、xdotool 和 ImageMagick，录像还需 ffmpeg。每次运行使用一个新证据目录。
