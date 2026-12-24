# zheng_net

`../zheng`（Spring + SpringMVC + MyBatis + Shiro + Dubbo）的 **.NET 10** 移植版本。

## 快速开始

```powershell
dotnet build Zheng.sln
dotnet test tests\Zheng.Tests\Zheng.Tests.csproj
cd src/Zheng.Web
dotnet run --urls http://127.0.0.1:5005
```

- 默认使用 SQLite 开发库（`src/Zheng.Web/zheng.db`，首次启动自动建表并导入原项目种子数据）。
- 管理后台：<http://127.0.0.1:5005/sso/login>，默认帐号 `admin` / `123456`。
- 公开站点：<http://127.0.0.1:5005/>（浏览器访问渲染页面；JSON 客户端仍可消费 `/`、`/blog`、`/news`、`/qa` 等接口）。
- 可选 Redis 会话存储：设置 `Zheng__Upms__SessionStore=Redis`（`ConnectionStrings__Redis=127.0.0.1:6379`）。
- 使用 MySQL：参考 [部署运行与验证](docs/05-部署运行与验证.md)，导入 `sql/zheng.sql` 并设置 `Database__Provider=MySql`。

## 文档

完整文档位于 [docs/](docs/README.md)：

- [架构设计](docs/01-架构设计.md)
- [模块对照与迁移说明](docs/02-模块对照与迁移说明.md)
- [数据库设计](docs/03-数据库设计.md)
- [API 接口文档](docs/04-API接口文档.md)
- [部署运行与验证](docs/05-部署运行与验证.md)
- [差异与后续扩展](docs/06-差异与后续扩展.md)
