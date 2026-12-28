# zheng · .NET 10 移植项目文档

本项目将 `../zheng`（基于 Spring + Spring MVC + MyBatis + Shiro + Dubbo 的 `zheng` 开源分布式系统）翻译为 **.NET 10 / ASP.NET Core 10 / EF Core 10** 的模块化单体应用。接口路径、返回结构、权限标识与核心业务逻辑尽量与原项目保持一致，同时采用 .NET 生态等价组件替换原有 Java 中间件与框架。

## 交付内容

| 路径 | 说明 |
| --- | --- |
| `Zheng.sln` | .NET 10 解决方案（10 个源码项目 + 1 个 xUnit 测试项目） |
| `src/Zheng.Common` | 公共层：`BaseResult`、校验器、分页器、MD5、雪花算法、请求工具、管理界面渲染器 |
| `src/Zheng.Data` | 数据层：`ZhengDbContext`、36 张表实体、EF Core 通用 `BaseService<T>` |
| `src/Zheng.Upms` | UPMS 模块：SSO 单点登录、RBAC 权限、用户/角色/组织/系统/日志/会话（内存 / Redis 双会话存储） |
| `src/Zheng.Cms` | CMS 模块：后台管理 CRUD + 前台博客/资讯/问答/搜索/专题/单页 |
| `src/Zheng.Ucenter` | Ucenter 模块：用户/第三方登录/详情/日志实体与服务、注册登录控制器 |
| `src/Zheng.Pay` | Pay 模块：9 张支付表实体与服务、支付宝电脑/手机网站支付与异步通知验签 |
| `src/Zheng.Oss` | OSS 模块：阿里云 OSS 直传 Policy、回调、演示接口 |
| `src/Zheng.Platform` | Api / Message / Wechat / Demo 模块（SignalR 消息推送服务端、测试接口、演示接口） |
| `src/Zheng.Message.Sdk` | 消息推送 SDK：`MessageHelper`（HTTP 推送客户端）与 `MessageClient`（SignalR 客户端），含 accessKey 鉴权 |
| `src/Zheng.Web` | ASP.NET Core 10 宿主：Cookie 认证、权限过滤、操作日志、内置管理后台与公开站点（服务端首屏渲染 + SPA）、SignalR、数据库初始化 |
| `tests/Zheng.Tests` | xUnit 自动化测试：工具类、认证、权限计算/排除、权限缓存与失效、权限树、用户权限隔离、会话存储、消息鉴权与历史、支付宝/OSS 签名、菜单排序、文章查询与阅读数自增、文章类目/标签关联、RSS 与站点地图，以及 `WebApplicationFactory` 端到端测试等 48 个用例 |
| `sql/zheng.sql` | 适配 MySQL 8.4 的建表 + 初始化脚本（36 张表） |
| `sql/seed-data.sql` | 供 SQLite 首次启动自动导入的 291 条种子数据（显式列名） |
| `docs/` | 架构、模块对照、数据库、API、部署验证与差异说明 |

## 快速启动（默认 SQLite，零外部依赖）

```powershell
dotnet build Zheng.sln
cd src/Zheng.Web
dotnet run --urls http://127.0.0.1:5005
```

- 首次启动自动创建 `src/Zheng.Web/zheng.db` 并导入原项目种子数据。
- 管理后台：<http://127.0.0.1:5005/sso/login>（种子帐号 `admin` / `123456`）。
- 公开站点（浏览器访问）：<http://127.0.0.1:5005/>（首页）、`/blog`、`/news`、`/qa`、`/topic/list` 等。
- API 接口（`Accept: application/json` 或 `?format=json`）：`/`、`/blog`、`/news`、`/qa`、`/test` 等返回 JSON。
- API 文档：<http://127.0.0.1:5005/openapi.html>（原始 OpenAPI：<http://127.0.0.1:5005/openapi/v1.json>，`/swagger` 重定向到文档页）。
- 消息推送演示：<http://127.0.0.1:5005/message-demo.html>（浏览器 SignalR SDK 连接、注册、订阅及 HTTP 推送测试）。
- 健康检查：<http://127.0.0.1:5005/health>。

## 使用 MySQL 运行

```powershell
# 1. 创建数据库并导入脚本（MySQL 8.4）
mysql -uroot -p -e "CREATE DATABASE zheng DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;"
mysql -uroot -p --default-character-set=utf8mb4 zheng -e "source d:/github/zheng_net/sql/zheng.sql"

# 2. 切换数据提供程序
$env:Database__Provider = "MySql"
$env:ConnectionStrings__Default = "Server=127.0.0.1;Port=3306;Database=zheng;Uid=root;Pwd=你的密码;charset=utf8mb4;"
cd src/Zheng.Web
dotnet run --urls http://127.0.0.1:5005
```

## 文档导航

1. [01-架构设计](01-架构设计.md)：原项目技术栈到 .NET 10 的架构映射、请求管线、认证授权流程。
2. [02-模块对照与迁移说明](02-模块对照与迁移说明.md)：Java 模块/类到 .NET 项目/类的对应关系与核心逻辑说明。
3. [03-数据库设计](03-数据库设计.md)：36 张表清单、MySQL 8.4 适配、SQLite/MySQL 双提供程序说明。
4. [04-API接口文档](04-API接口文档.md)：全部接口、权限标识、参数与返回示例。
5. [05-部署运行与验证](05-部署运行与验证.md)：环境、构建、运行、已执行的验证清单与结果。
6. [06-差异与后续扩展](06-差异与后续扩展.md)：移植取舍、已知差异、后续可扩展方向。
