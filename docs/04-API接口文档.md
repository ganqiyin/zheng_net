# 04-API接口文档

## 1. 通用约定

- **基础地址**：默认 `http://127.0.0.1:5005`（单宿主同时承载原 upms / cms-admin / cms-web / api / message / oss / demo 接口）。
- **响应格式**：JSON，字段 camelCase；统一结果结构与原 `BaseResult` 一致：

```json
{ "code": 1, "message": "success", "data": {} }
```

`code=1` 表示成功，`code=0` 表示业务失败，`401` 未登录，`403` 无权限，`500` 服务器异常（`code=0`，`message` 为异常信息）。

- **分页列表响应**：`{ "rows": [ ... ], "total": 100 }`。
- **分页请求参数**：`offset`（默认 0，负数按 0 处理）、`limit`（默认 10，≤0 按 10 处理，上限 1000，超过按 1000 截断）、`sort`（实体属性名或下划线列名）、`order`（`asc` / `desc`）。
- **请求编码**：与原 Spring MVC 表单提交一致，参数使用 `application/x-www-form-urlencoded` 或 query string（POST 创建/更新、权限分配、SSO 登录等）；`POST /message/publish` 使用 `application/json`。批量 ID 路径参数 `{ids}` 支持 `1-2-3`（原项目格式）与 `1,2,3`。
- **认证方式**：Cookie `zheng-upms-server-session-id`（登录 `/sso/login` 后由服务端签发，HttpOnly）。需登录的接口未登录时返回 `401 {"code":401,"message":"未登录","data":null}`；AJAX 请求（带 `X-Requested-With: XMLHttpRequest` 或 `Accept: application/json`）直接返回 JSON，普通浏览器 GET 访问会 302 跳转 `/sso/login`。
- **权限校验**：后台接口带权限标识，用户不具备对应权限时返回 `403 {"code":403,"message":"无权限","data":"权限值"}`。
- **视图接口与 JSON 扩展**：原 JSP 视图路径（如 `/manage/*/index`、`create`、`update`、`/manage/user/organization/{id}`、`/manage/user/role/{id}`、`/manage/role/permission/{id}`）在浏览器直接访问时返回内置 SPA HTML；其中 `GET /manage/user/organization/{id}` 与 `GET /manage/user/role/{id}` 带 `X-Requested-With: XMLHttpRequest` 时返回页面回显所需的 JSON 数据。
- **前台页面内容协商**：CMS 前台 GET 页面路径（`/`、`/blog`、`/news`、`/qa` 及其 `category/{alias}`、`tag/{alias}`、`details|article|question/{id}`、`/page/{alias}`、`/search/{keyword}`、`/topic/list`、`/topic/{id}`）在请求头 `Accept` 包含 `text/html` 时返回公开站点 SPA（`site.html`）；`Accept: application/json`、`X-Requested-With: XMLHttpRequest` 或默认 `*/*` 返回等价 JSON；可在 URL 追加 `format=json` 强制 JSON。返回 HTML 时按路径及数据库记录注入 `<title>`、description 与 canonical（频道首页/类目/标签/搜索页使用系统、类目、标签的实际名称与描述，搜索页描述含结果数量；文章/问答详情、单页与专题详情使用实际标题），并输出服务端首屏渲染内容（未执行脚本时即可看到列表、正文与评论表单）。POST 评论/回答接口始终返回 JSON。

## 2. SSO 单点登录

| 方法 | 路径 | 参数 | 说明 |
| --- | --- | --- | --- |
| GET | `/sso/index` | `appid`、`backurl` | 校验 `upms_system.name=appid` 存在后 302 到 `/sso/login?backurl=...`；无效返回 400 |
| GET | `/sso/login` | `backurl` | 已登录且存在 SSO code 时 302 回 `backurl?upms_code=...&upms_username=...`；否则返回登录 HTML |
| POST | `/sso/login` | `username`、`password`、`rememberMe`（可选）、`backurl`（可选） | 登录并签发 Cookie，返回 `data` 为 backurl 或系统 basepath；按客户端 IP 固定窗口限流（默认每分钟 10 次；Redis 会话模式下为多实例共享的 Redis 限流），超限返回 HTTP 429 与 `{"code":429,"message":"too many login attempts","data":"login rate limit: 10 per 60s"}` |
| POST | `/sso/code` | `code` | 校验一次性 code 是否有效 |
| GET | `/sso/logout` | - | 注销会话并清除 Cookie，302 到 Referer 或 `/` |

登录成功、登录失败（帐号不存在/密码错误/帐号已锁定）与退出登录均写入 `upms_log`（`description` 为 `登录成功`/`登录失败`/`退出登录`，`parameter` 仅包含 `username` 与失败原因，不记录密码），可在后台操作日志接口按关键字检索。

结果码（`UpmsResultConstant`）：`0 failed`、`1 success`、`10001 Invalid length`、`10101..10105` 登录校验失败；`data` 为中文提示，如 `密码错误！`、`帐号不存在！`、`帐号已锁定！`。

登录示例：

```http
POST /sso/login
Content-Type: application/x-www-form-urlencoded

username=admin&password=123456&backurl=/manage/index
```

```json
{ "code": 1, "message": "success", "data": "/manage/index" }
```

密码错误示例：

```json
{ "code": 10104, "message": "Password error", "data": "密码错误！" }
```

SSO 已登录回跳（302）：

```text
Location: /manage/index?upms_code=eb4c7333-9a87-4074-831a-c4f44b890df3&upms_username=admin
```

`POST /sso/code`：

```json
// code 有效
{ "code": 1, "message": "success", "data": "eb4c7333-9a87-4074-831a-c4f44b890df3" }
// code 无效
{ "code": 0, "message": "failed", "data": "无效code" }
```

## 3. UPMS 后台接口

权限标识：`upms:{resource}:read` 查询、`create` 新增、`update` 修改、`delete` 删除；`resource` ∈ `user / role / permission / organization / system / log / session`。额外权限：`upms:user:organization`、`upms:user:role`、`upms:user:permission`、`upms:role:permission`、`upms:session:forceout`。

### 3.1 首页

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/index` | 登录 | 控制台首页（内置 SPA HTML） |

### 3.2 用户 `/manage/user`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/user/index` | `upms:user:read` | 用户管理页（SPA） |
| GET | `/manage/user/list` | `upms:user:read` | 列表；`search` 匹配 `realname`/`username`；响应已脱敏，仅返回 `userId/username/realname/avatar/phone/email/sex/locked/ctime`，不返回 `password`/`salt` |
| GET | `/manage/user/create` | `upms:user:create` | 新增页（SPA） |
| POST | `/manage/user/create` | `upms:user:create` | 新增；表单字段 `username`(1~20)、`password`(5~32)、`realname`、`phone`、`email`、`sex`、`locked`、`avatar`；服务端生成 salt 与 `MD5(password+salt)`、`ctime`；帐号重复返回 `{code:0,message:"failed",data:"帐号名已存在！"}` |
| GET | `/manage/user/delete/{ids}` | `upms:user:delete` | 批量删除 |
| GET | `/manage/user/update/{id}` | `upms:user:update` | 修改页（SPA） |
| POST | `/manage/user/update/{id}` | `upms:user:update` | 修改；校验 `username`、`realname`；忽略密码字段 |
| GET | `/manage/user/organization/{id}` | `upms:user:organization` | 普通请求返回分配页（SPA）；带 `X-Requested-With: XMLHttpRequest` 时返回 JSON 扩展 `{ organizations, userOrganizations }` 供页面回显 |
| POST | `/manage/user/organization/{id}` | `upms:user:organization` | 表单多值 `organizationId`，先清空后重建用户组织；返回 `{code:1,message:"success",data:""}` |
| GET | `/manage/user/role/{id}` | `upms:user:role` | 普通请求返回分配页（SPA）；带 `X-Requested-With: XMLHttpRequest` 时返回 JSON 扩展 `{ roles, userRoles }` 供页面回显 |
| POST | `/manage/user/role/{id}` | `upms:user:role` | 表单多值 `roleId`，先清空后重建用户角色；返回 `{code:1,message:"success",data:""}` |
| GET/POST | `/manage/user/permission/{id}` | `upms:user:permission` | GET 返回分配页（SPA，内置 增加权限 type=1 / 排除权限 type=-1 切换）；POST `datas=[{"id":..,"checked":true,"type":1}]` 维护当前用户增/减权限（删除仅作用于当前 `user_id`） |

### 3.3 组织 `/manage/organization`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/organization/index` | `upms:organization:read` | 页面 |
| GET | `/manage/organization/list` | `upms:organization:read` | 列表；`search` 匹配 `name` |
| GET/POST | `/manage/organization/create` | `upms:organization:create` | 新增（`name` 1~20），写入 `ctime` |
| GET | `/manage/organization/delete/{ids}` | `upms:organization:delete` | 删除 |
| GET/POST | `/manage/organization/update/{id}` | `upms:organization:update` | 修改 |

### 3.4 角色 `/manage/role`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/role/index` | `upms:role:read` | 页面 |
| GET | `/manage/role/list` | `upms:role:read` | 列表；`search` 匹配 `title` |
| GET | `/manage/role/create` / POST | `upms:role:create` | 新增（`name`、`title` 1~20），写入 `ctime`/`orders` |
| GET | `/manage/role/delete/{ids}` | `upms:role:delete` | 删除 |
| GET | `/manage/role/update/{id}` / POST | `upms:role:update` | 修改 |
| GET | `/manage/role/permission/{id}` | `upms:role:permission` | 角色权限分配页（SPA） |
| POST | `/manage/role/permission/{id}` | `upms:role:permission` | `datas=[{"id":..,"checked":true}]`：checked 新增关联，未勾选删除关联 |

### 3.5 权限 `/manage/permission`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/permission/index` | `upms:permission:read` | 页面 |
| GET | `/manage/permission/list` | `upms:permission:read` | 列表；参数 `search`（name）、`type`（0 全部）、`systemId`（0 全部） |
| POST | `/manage/permission/role/{id}` | `upms:permission:read` | 返回角色权限树 JSON 数组 |
| POST | `/manage/permission/user/{id}` | `upms:permission:read` | 表单/query `type`（0 或 1），返回用户权限树 JSON 数组 |
| GET/POST | `/manage/permission/create` | `upms:permission:create` | 新增（`name` 1~20），写入 `ctime`/`orders` |
| GET | `/manage/permission/delete/{ids}` | `upms:permission:delete` | 删除 |
| GET/POST | `/manage/permission/update/{id}` | `upms:permission:update` | 修改 |

权限树节点字段：`id`、`name`、`nocheck`（仅系统节点）、`open`、`checked`（已勾选时出现）、`children`（有子节点时出现）。

示例 `POST /manage/permission/role/1` 响应节选：

```json
[
  {
    "id": 1, "name": "权限管理系统", "nocheck": true, "open": true,
    "children": [
      {
        "id": 1, "name": "系统组织管理", "open": true, "checked": true,
        "children": [
          {
            "id": 2, "name": "系统管理", "open": true, "checked": true,
            "children": [
              { "id": 24, "name": "新增系统", "open": true, "checked": true },
              { "id": 25, "name": "编辑系统", "open": true, "checked": true },
              { "id": 26, "name": "删除系统", "open": true, "checked": true }
            ]
          }
        ]
      }
    ]
  }
]
```

### 3.6 系统 `/manage/system`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/system/index` | `upms:system:read` | 页面 |
| GET | `/manage/system/list` | `upms:system:read` | 列表；`search` 匹配 `title` |
| GET/POST | `/manage/system/create` | `upms:system:create` | 新增（`name`、`title` 1~20），写入 `ctime`/`orders` |
| GET | `/manage/system/delete/{ids}` | `upms:system:delete` | 删除 |
| GET/POST | `/manage/system/update/{id}` | `upms:system:update` | 修改 |

### 3.7 日志 `/manage/log`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/log/index` | `upms:log:read` | 页面 |
| GET | `/manage/log/list` | `upms:log:read` | 列表；`search` 匹配 `description` |
| GET | `/manage/log/delete/{ids}` | `upms:log:delete` | 删除 |

### 3.8 会话 `/manage/session`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/session/index` | `upms:session:read` | 页面 |
| GET | `/manage/session/list` | `upms:session:read` | 在线会话列表 `{total, rows}`；行字段 `id`、`username`、`userAgent`、`host`、`status`（`on_line`/`off_line`/`force_logout`）、`startTimestamp`、`lastAccessTime`、`timeout`、`attributes` |
| GET | `/manage/session/forceout/{ids}` | `upms:session:forceout` | 强制下线，`ids` 逗号分隔；被强制退出的会话后续请求返回 401 |

## 4. CMS 后台接口

以下 8 个资源遵循统一模式：`{res}` ∈ `article / category / comment / menu / page / setting / tag / topic`。

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/{res}/index` | `cms:{res}:read` | 列表页面（SPA） |
| GET | `/manage/{res}/list` | `cms:{res}:read` | 列表 `{rows,total}` |
| GET | `/manage/{res}/create` | `cms:{res}:create` | 新增页面（SPA） |
| POST | `/manage/{res}/create` | `cms:{res}:create` | 新增（见下表校验/默认字段） |
| GET | `/manage/{res}/delete/{ids}` | `cms:{res}:delete` | 删除 |
| GET | `/manage/{res}/update/{id}` | `cms:{res}:update` | 修改页面（SPA） |
| POST | `/manage/{res}/update/{id}` | `cms:{res}:update` | 按主键选择性更新 |

各资源校验与新增默认字段：

| 资源 | 校验 | 新增默认字段 |
| --- | --- | --- |
| `article` | `title` 1~200 | `ctime`、`orders`=当前毫秒，`readnumber=0`，`type/allowcomments/status` 缺省为 1 |
| `category` | `name` 1~20 | `ctime`、`orders`=当前毫秒，`type` 缺省 1 |
| `comment` | 无 | `ctime`=当前毫秒，`status` 缺省 1 |
| `menu` | `name` 1~20 | `orders`=当前毫秒 |
| `page` | `title` 1~20 | `ctime`、`orders`=当前毫秒 |
| `setting` | `settingKey` 1~20 | 无 |
| `tag` | `name` 1~20 | `ctime`、`orders`=当前毫秒，`type` 缺省 1 |
| `topic` | `title` 1~100 | `ctime`=当前毫秒 |

文章类目/标签关联（CMS 扩展）：

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/article/relations/{id}` | `cms:article:read` | 返回 `{ article, categories, tags, categoryIds, tagIds }`；`id=0` 时 `article=null`、已选数组为空，用于新增页回显 |
| POST | `/manage/article/create` / `/manage/article/update/{id}` | `cms:article:create` / `cms:article:update` | 在原有表单字段外可提交多值 `categoryIds`、`tagIds` 与 `syncRelations=1`；`syncRelations=1` 时先清空后重建该文章的类目/标签关联（未传数组视为清空） |
| GET | `/manage/article/delete/{ids}` | `cms:article:delete` | 删除文章时同步清理 `cms_article_category` 与 `cms_article_tag` 关联 |

菜单上下移：

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/manage/menu/up/{id}` | `cms:menu:up` | 与同级上一菜单交换 `orders`；无上一项返回 `{code:0,message:"failed",data:"不能上移了！"}` |
| GET | `/manage/menu/down/{id}` | `cms:menu:down` | 与同级下一菜单交换 `orders`；无下一项返回 `data:"不能下移了！"` |

CMS 结果码（`CmsResultConstant`）：`0 failed`、`1 success`、`20001 File type not supported!`、`20002 Invalid length`（`data` 为校验错误列表）、`20003 Invalid parameter`。

创建文章示例：

```http
POST /manage/article/create
Content-Type: application/x-www-form-urlencoded

title=.NET10+迁移测试文章&author=zheng&description=dotnet10+port&status=1&type=1&allowcomments=1&content=<p>hello .NET 10</p>&systemId=2&userId=1
```

```json
{ "code": 1, "message": "success", "data": 1 }
```

## 5. CMS 前台接口

原 Thymeleaf 页面在 .NET 端返回等价数据 JSON（字段对应原模板模型）。

### 5.1 首页与博客/资讯/问答

| 方法 | 路径 | 参数 | 返回 |
| --- | --- | --- | --- |
| GET | `/` | - | `{ systems, categories, tags, latestArticles }`；`latestArticles` 为全站最新 5 篇已发布文章（`ctime desc`） |
| GET | `/blog` | `page`（默认 1）、`sort`（默认 orders）、`order`（默认 desc） | `{ system, categories, tags, articles, hotArticles, total, page, rows:10 }`；`hotArticles` 为同系统已发布文章按阅读数降序前 5 篇 |
| GET | `/blog/category/{alias}` | `page` | `{ system, category, articles, hotArticles, total, page, rows }` |
| GET | `/blog/tag/{alias}` | `page` | `{ system, tag, articles, hotArticles, total, page, rows }` |
| GET | `/blog/details/{articleId}` | - | `{ article, system, comments, commentTotal, hotArticles, relatedArticles, prevArticle, nextArticle }`；访问时 `article.readnumber` 原子加 1 并返回最新值；`comments` 为状态正常的评论按 `ctime` 倒序最新 50 条，`commentTotal` 为评论总数；`relatedArticles` 为同系统已发布文章（排除当前文章，按发布时间倒序前 5 篇）；`prevArticle`/`nextArticle` 为同系统已发布文章按 `ctime` 升序相邻的上一篇/下一篇（无则为 `null`） |
| POST | `/blog/comment/{articleId}` | 表单字段同 `cms_comment`（如 `content`、`pid`） | `{ code:1, message:"success", data:count }` |
| GET | `/news` | 同 `/blog` | 同 `/blog`（`system.code=news`） |
| GET | `/news/category/{alias}` | `page` | 类目资讯列表 |
| GET | `/news/tag/{alias}` | `page` | 标签资讯列表 |
| GET | `/news/article/{articleId}` | - | 同 `/blog/details/{articleId}`（`system.code=news`，含 `comments`/`commentTotal`/`hotArticles`/`relatedArticles`/`prevArticle`/`nextArticle`）；访问时 `article.readnumber` 原子加 1 |
| POST | `/news/comment/{articleId}` | 表单字段同 `cms_comment` | `{ code:1, ... }` |
| GET | `/qa` | 同 `/blog` | 问答列表（`system.code=qa`） |
| GET | `/qa/category/{alias}` | `page` | 类目问答列表 |
| GET | `/qa/tag/{alias}` | `page` | 标签问答列表 |
| GET | `/qa/question/{articleId}` | - | 同 `/blog/details/{articleId}`（`system.code=qa`，含 `comments`/`commentTotal`/`hotArticles`/`relatedArticles`/`prevArticle`/`nextArticle`）；访问时 `article.readnumber` 原子加 1 |
| POST | `/qa/answer/{articleId}` | 表单字段同 `cms_comment` | `{ code:1, ... }` |

评论提交服务端自动填充：`ctime` 当前毫秒、`articleId`、`userId=1`、`status=1`、`ip`（X-Forwarded-For / X-Real-IP / 连接地址）、`agent`（User-Agent）、`systemId`（按前台系统 code 查询）。提交前校验 `content`（去除首尾空白后 1~1000 字，不通过返回 `{code:20002,data:[...]}`）；同一 IP 在 10 秒内对同一文章重复提交相同内容返回 `{code:0,message:"failed",data:"请勿重复提交评论"}`。评论/回答提交按客户端 IP 固定窗口限流（`Zheng:Security:CommentPermitLimit`、`CommentRateLimitWindowSeconds`，默认每分钟 10 次；Redis 会话模式下由 Redis 实现多实例共享额度），超限返回 HTTP 429 与 `{"code":429,"message":"too many comment submissions","data":"comment rate limit: 10 per 60s"}`。

### 5.2 单页、搜索、专题

| 方法 | 路径 | 参数 | 返回 |
| --- | --- | --- | --- |
| GET | `/page/{alias}` | - | `{ page }` |
| GET | `/search/{keyword}` | `page`、`sort`、`order` | `{ keyword, articles, total, page, rows }`（按标题或描述包含关键字、status=1） |
| GET | `/topic/list` | `page` | `{ topics, total, page, rows }` |
| GET | `/topic/{topicId}` | - | `{ topic }` |
| GET | `/rss.xml` | - | RSS 2.0 订阅，返回全部已发布文章最近 20 条（`application/rss+xml`） |
| GET | `/blog/rss.xml`、`/news/rss.xml`、`/qa/rss.xml` | - | 按系统分频道的 RSS 2.0，链接分别指向 `/blog/details/{id}`、`/news/article/{id}`、`/qa/question/{id}` |
| GET | `/sitemap.xml` | - | 站点地图（`application/xml`）：首页、博客/资讯/问答、类目/标签、已发布文章、单页与专题 URL，并对类目/标签/文章/单页/专题输出 `<lastmod>`（UTC `yyyy-MM-dd`） |
| GET | `/robots.txt` | - | 爬虫规则：允许抓取、禁止 `/manage/` 与 `/sso/`，声明 `Sitemap` 地址 |

## 6. Ucenter 接口

| 方法 | 路径 | 参数 | 返回 |
| --- | --- | --- | --- |
| GET | `/signup` | - | 注册 HTML 页面 |
| POST | `/signup` | `nickname`、`password`（可选） | 无参数时兼容原桩实现返回 `{code:1,message:"success",data:""}`；提供昵称与密码时校验昵称 1~20 字、密码 5~32 字及昵称唯一，通过后写入 `ucenter_user`（加盐 MD5）并返回新 `userId`；校验失败返回 `{code:0}`（重复昵称 `data:"昵称已存在！"`） |
| GET | `/signin` | - | 登录 HTML 页面 |
| POST | `/signin` | `nickname`、`password`（可选） | 无参数时兼容原桩实现返回 `{code:1,message:"success",data:""}`；提供昵称与密码时按昵称查询并比对加盐 MD5 密码，成功返回 `data:userId`，不存在返回 `{code:0,data:"帐号不存在！"}`，密码错误返回 `{code:0,data:"密码错误！"}` |
| GET | `/signout` | - | 纯文本 `signout` |
| GET | `/password_reset` | - | 找回密码 HTML 页面 |

结果码（`UcenterResultConstant`）：`0 failed`、`1 success`。

## 7. Pay 接口

| 方法 | 路径 | 参数 | 返回 |
| --- | --- | --- | --- |
| GET | `/alipay/pay/pc` | `outTradeNo`、`totalAmount`、`subject`（均可选） | 已配置时返回自动提交的支付宝电脑网站支付表单 HTML；未配置返回 `{code:0,message:"failed",data:"alipay not configured"}` |
| GET | `/alipay/pay/wap` | 同上 | 手机网站支付（同上） |
| POST | `/alipay/notifyUrl` | 支付宝异步通知表单参数（含 `sign`、`sign_type`） | 验签成功纯文本 `success`，失败 `failed` |
| GET | `/alipay/returnUrl` | 支付宝同步回跳 query 参数（含 `sign`、`sign_type`） | 验签成功返回支付结果 HTML，失败返回“支付结果验签失败” HTML |
| GET | `/alipay/pay/query` | `outTradeNo`（必填） | 调用 `alipay.trade.query`（REST 表单 POST 到 `Alipay:Gateway`），成功返回 `{code:1,message:"success",data:{...响应节点}}`；未配置/参数缺失/网关失败返回 `code=0` |

配置项：`Alipay:AppId`、`Alipay:RsaPrivateKey`（PKCS#8，支持带/不带 PEM 头）、`Alipay:AlipayPublicKey`、`Alipay:Gateway`、`Alipay:Charset`、`Alipay:SignType`、`Alipay:ReturnUrl`、`Alipay:NotifyUrl`。签名实现见 `AlipayService`：请求签名剔除 `sign`（保留 `sign_type`），异步通知/回跳验签剔除 `sign`、`sign_type` 与空值。

## 8. OSS 接口

| 方法 | 路径 | 参数 | 返回 |
| --- | --- | --- | --- |
| GET | `/aliyun/oss/policy` | `callback`（可选，JSONP 回调名） | 直传参数：`OSSAccessKeyId`、`policy`、`signature`、`dir`、`callback`、`action`；带 `callback` 时返回 `callback(json)` |
| POST | `/aliyun/oss/callback` | 表单 `filename`、`size`、`mimeType`、`width`、`height` | `{code:1,message:"success",data:{ filename, size, mimeType, width, height }}`，`filename` 为拼接后的公网 URL |
| POST | `/aliyun/oss/upload` | multipart `file`；可选 `dir`（默认 `yyyyMMdd`）、`objectKey` | 服务端通过 OSS REST API（PUT Object，Signature V1）中转上传文件流；成功返回 `{code:1,message:"success",data:{ url, key, size, mimeType }}`；未配置返回 `data:"aliyun oss not configured"` |
| GET | `/aliyun/oss/download` | `key` | 服务端通过 OSS REST API（GET Object）中转下载并返回文件流；未配置/缺少 key/失败返回 JSON `{code:0,message:"failed",data:"..."}` |
| GET | `/demo/aliyun/upload1` | - | 已配置 AccessKey 返回 `success`，否则返回未配置提示 |
| GET | `/demo/aliyun/upload2` | - | 同上 |
| GET | `/demo/aliyun/download1` | - | 已配置返回空字符串，否则返回未配置提示 |
| GET | `/demo/aliyun/download2` | - | 返回公网文件 URL |
| GET | `/demo/aliyun/upload` | - | `{ policy: {...} }` |

## 9. 其他接口

| 模块 | 方法 | 路径 | 说明 |
| --- | --- | --- | --- |
| API | GET | `/test` | 纯文本 `hello,world!`（`ApiService.Hello("world")`） |
| Message | GET | `/index` | 纯文本 `index` |
| Message | POST | `/message/publish` | JSON 请求体 `PublishDto`：`type`=`broadcast`/`topics`/`clients`、`namespace`、`accessKey`、`topics`、`clients`、`payload`（也可用请求头 `X-AccessKey`）；鉴权失败返回 `{code:401,message:"unauthorized",data:"invalid accessKey"}`；成功返回 `{code:1,message:"success",data:null}`，非法请求返回 `{code:-1,message:"error",data:"publish error"}`；成功推送后写入消息历史（最近 200 条；内存模式进程内环形缓冲，Redis 模式写入 `{SessionKeyPrefix}message:history` 列表） |
| Message | GET | `/message/history` | 查询最近推送记录（最新在前）；query：`limit`（默认 20，最大 200）、`namespace`（可选过滤）、`accessKey`（或请求头 `X-AccessKey`）；成功返回 `{code:1,message:"success",data:[{type,namespace,payload,topics,clients,time}]}`，鉴权失败返回 `code:401`；Redis 会话模式下读取 Redis 列表，可跨实例/重启保留最近 200 条 |
| Message | WebSocket | `/message-hub?accessKey=1` | SignalR Hub：连接需携带 `accessKey` 查询参数（或 `X-AccessKey` 头），启用鉴权时密钥错误会中断连接；客户端方法 `Register(clientId)`、`SubscribeTopics(topics)`；服务端推送事件 `message(payload, namespace)` |
| Wechat | - | - | 仅保留 `WechatAppService` 骨架，无对外路由 |
| Demo | GET | `/jsp` | 演示 HTML |
| Demo | GET | `/thymeleaf` | `{ host, users: [{id,age,name}] }` |
| 宿主附加 | GET | `/health` | `{ "status": "ok", "framework": ".NET 10", "database": "ok", "provider": "Sqlite", "version": "1.0.0.0", "uptimeSeconds": 12 }`；数据库不可连接时 `status="degraded"`、`database="unavailable"`；`provider` 取自 `Database:Provider`（未配置默认 `Sqlite`） |
| 宿主附加 | GET | `/openapi/v1.json` | OpenAPI 3 文档（Swashbuckle.AspNetCore 生成，标题 `zheng .NET 10 API`） |
| 宿主附加 | GET | `/openapi.html` | 本地离线 API 文档页（加载 `/openapi/v1.json`，支持路径/方法/摘要过滤与操作详情展开） |
| 宿主附加 | GET | `/swagger` | 302 重定向到 `/openapi.html` |

消息推送示例：

```http
POST /message/publish
Content-Type: application/json

{ "type": "broadcast", "namespace": "/", "accessKey": "1", "payload": { "msg": "hello" } }
```

```json
{ "code": 1, "message": "success", "data": null }
```

鉴权失败响应（`Zheng:Message:AccessKey` 非空且请求未携带或携带错误密钥）：

```json
{ "code": 401, "message": "unauthorized", "data": "invalid accessKey" }
```

.NET SDK 用法（`Zheng.Message.Sdk` 项目）：

```csharp
// HTTP 推送客户端：自动附带 accessKey
var helper = new MessageHelper("http://127.0.0.1:5005", "1");
await helper.BroadcastAsync(new { msg = "hello" }, "/sys");
await helper.PublishToTopicsAsync(new[] { "news" }, new { msg = "topic" }, "/sys");
await helper.PublishToClientsAsync(new[] { "client-1" }, new { msg = "direct" }, "/sys");

// SignalR 客户端：连接 /message-hub 并接收 message(payload, namespace)
await using var client = new MessageClient("http://127.0.0.1:5005/message-hub", "1");
client.MessageReceived += (payload, ns) => Console.WriteLine($"[{ns}] {payload}");
await client.StartAsync();
await client.RegisterAsync("client-1");
await client.SubscribeTopicsAsync(new[] { "news" });
```

浏览器端 SDK（`wwwroot/js/zheng-message.js`，依赖本地 `wwwroot/js/signalr.min.js`，`@microsoft/signalr` 8.0.7）：

```html
<script src="/js/signalr.min.js"></script>
<script src="/js/zheng-message.js"></script>
<script>
const client = new ZhengMessageClient({
  hubUrl: location.origin + '/message-hub',
  accessKey: '1'
});
client.onStatus((status, detail) => console.log(status, detail));
client.onMessage((payload, ns) => console.log(ns, payload));
await client.start();
await client.register('web-1');
await client.subscribeTopics(['news']);
// await client.stop();
</script>
```

内置演示页 `GET /message-demo.html` 提供连接/断开、注册客户端、订阅主题，以及通过 `POST /message/publish` 发送广播、主题、点对点测试消息并实时显示收到的推送；“加载历史”按钮调用 `GET /message/history` 展示最近推送记录。

## 10. 在线 API 文档

- 浏览器打开 `http://127.0.0.1:5005/openapi.html` 查看全部控制器接口；页面支持关键字过滤、全部展开/收起、点击接口行展开参数/请求体/响应说明。
- 原始 OpenAPI JSON：`http://127.0.0.1:5005/openapi/v1.json`。
- 管理后台右上角提供“API 文档”入口；控制器上的 `[ApiOperation("...")]` 会自动映射为接口 summary。
- 文档页与 JSON 端点无需登录即可访问；敏感接口的权限要求仍以各控制器 `[RequiresPermissions]` 校验为准。
