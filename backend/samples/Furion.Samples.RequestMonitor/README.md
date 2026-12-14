# Furion.Samples.RequestMonitor

> 用 `ActivityListener` 旁路观测**全部** HTTP 请求：宿主端点、其他插件端点、管理面都在内。
> 插件不进入宿主管道，也不拦截请求，只做只读记录。

## 1. 观测方式

插件中间件只处理归属本插件的请求，宿主端点、其他插件端点与平台保留路径（`/furion`、`/api`）都不进入插件分支；插件也拿不到 `IStartupFilter`、`IApplicationBuilderFactory`、`IMiddlewareFactory` 这类全局管道入口。

样例订阅运行时自带的请求活动源，覆盖全部请求，随插件装卸，只读。

## 2. 能看到什么

| 字段 | 来源 |
| --- | --- |
| `method` | 活动标签 `http.request.method`，旧版运行时回退 `http.method` |
| `path` | 活动标签 `url.path`，旧版运行时回退 `http.target`，都没有时用活动显示名 |
| `statusCode` | 活动标签 `http.response.status_code`，旧版运行时回退 `http.status_code` |
| `durationMilliseconds` | 活动时长 |
| `timestampUtc` | 记录写入时刻 |

订阅的活动源：新版运行时为 `Microsoft.AspNetCore`，旧版为 `Microsoft.AspNetCore.Hosting`，两者都监听；只记录 `ActivityKind.Server` 的活动。

**拿不到**：请求头、请求体、响应体、`HttpContext`。要读写这些内容，必须走宿主模块、进程型根槽反代，或新增内核级请求观测扩展点。

## 3. 根地址与端点

插件根地址 `/furion/sample-request-monitor` 由清单声明落到面板：

```json
{ "home": "/Monitor" }
```

内核在根地址回答 302 到该路径。换 `RoutePrefix` 或换插件标识都不用改代码；目标解析不出来时插件启用失败。

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| `GET` | `/furion/sample-request-monitor` | 302 到面板 |
| `GET` | `/furion/sample-request-monitor/monitor` | 观测面板，服务端渲染，每 2 秒整页刷新 |
| `POST` | `/furion/sample-request-monitor/monitor/clear` | 清空记录并回到面板 |
| `GET` | `/furion/sample-request-monitor/requests?limit=50` | 最近请求，最新在前，上限 500 条 |
| `GET` | `/furion/sample-request-monitor/stats?limit=20` | 总数、慢请求数、按方法与状态码类别计数、最近请求 |
| `DELETE` | `/furion/sample-request-monitor/requests` | 清空记录与计数 |

`limit` 缺省为 50 与 20，超过 500 按 500 返回。

## 4. 快速验证

```powershell
# 1. 打包（自动带上本样例）
pwsh backend/scripts/pack-sample-plugins.ps1 -Configuration Release

# 2. 把产物目录作为随包分发目录启动宿主
dotnet run --project backend/samples/Furion.Samples.Host -- `
  --urls http://127.0.0.1:5299 `
  --Furion:PluginHost:BundledDirectory backend/samples/artifacts `
  --Furion:PluginHost:PackageTrustPolicy Warn

# 3. 随便打几个请求（包含不存在的路径，验证 404 也被记录）
curl.exe -s -o NUL -w "%{http_code}`n" http://127.0.0.1:5299/
curl.exe -s -o NUL -w "%{http_code}`n" http://127.0.0.1:5299/not-exists
curl.exe -s http://127.0.0.1:5299/furion/sample-request-monitor/stats

# 4. 直接打开插件根地址，会自动跳到面板（每 2 秒整页刷新）
start http://127.0.0.1:5299/furion/sample-request-monitor
```

`stats` 里的 `total` 会包含上面每一个请求，`byStatusClass` 会同时出现 `4xx` 与 `2xx`；面板会把同样的数据渲染成表格，慢请求标红。

## 5. 安全与零残留

- 面板与两个 JSON 端点默认按插件端点规则处理；宿主配置了回退授权策略时要求登录。**样例给控制器标了 `[AllowAnonymous]`**，要只给管理员看，去掉该标注并给端点加 `[Authorize]` 或权限元数据。
- 记录只含方法与路径，不含请求头、请求体与响应体。
- `StopAsync` 退订监听器，记录随插件容器释放；监听器本身若被遗留，诊断监听器缓存锚点会在卸载时摘除。
- 存储上限 500 条，不随请求数增长。

## 6. 资源与开销

- 订阅后宿主会为每个请求创建活动，属于采样开关打开的效果；关闭插件即恢复。
- 回调在请求线程上同步执行，只做一次内存写入，异常自行吞掉，不影响请求结果。
- 每个请求都会多一次标签读取与一次入队；高频站点请按需调低采样或改成计数聚合。
