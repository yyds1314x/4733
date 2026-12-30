# 战雷涂装工坊 · 桌面原生版 Agent 全功能说明（v26）

v26 在 v25（146 个新版动作）基础上新增 4 个 3D 多槽位/UV 岛约束投影与验证动作：`uv.islands3d`、`point.pickInfo`、`paint.project3d`、`texture.cleanupOutside`，动作总数 **150 个**；`texture.verify` 的 `screenPoints` 增加跨槽位/跨岛校验，版本串 `native-2.0-v26`。并保留桌面版原有的扁平动作接口。

## 一、默认涂装设计定向

- 文件：`agent工具\默认涂装设计定向.md`（原版 perf141 rev11，24 种风格，约 130 KB），随包分发。
- 读取方式（HTTP 本地 Agent）：
  - `session.direction`：返回版本、日期、标题、风格列表与全文 `text`。
  - `session.direction` + `{"style":"light_anime"}`：只返回该风格的 `section`。
  - `session.direction` + `{"meta":true}`：只返回元信息与风格列表。
- 做涂装前先取 `session.direction` 确定设计规范，再按 `session.schema` 查动作，用 `uv.islands` / `uv.lookup` / `texture.edit` / `texture.verify` 完成「查位置 → 改贴图 → 回读验证」。

## 二、Agent 入口

- 默认端口由环境变量 `WT_AGENT_PORT` 控制；未设置时与界面设置一致。
- 请求格式（GET 或 POST 均可）：
  - `GET http://127.0.0.1:<端口>/action?action=session.ping`
  - `POST http://127.0.0.1:<端口>/action?action=session.batch`
    `Content-Type: application/json`，请求体为 JSON 参数对象。
- 返回：成功 `{"ok":true,...}`；失败 `{"ok":false,"code":"E_xxx","error":"..."}`。
- 所有新版动作名大小写不敏感，推荐按 `session.schema` 返回的规范名调用。

## 三、v25 新增 / 重点修复的动作

### 1. `uv.islands` — 查询 UV 岛（真实实现，不再返回 E_UNSUPPORTED）
入参：`slot`（槽位序号或贴图名，如 `su_100_body_c`，可省略=全部槽位）、`sort`（`area` 默认 / `u` / `v`）、`limit`（≤500）。
返回：`total`、`islands[{ islandId, slot, slotName, u0, v0, u1, v1, area, areaPct, faces, sharedTexel, center:[u,v], bbox }]`。
说明：同一槽位内按「顶点位置 + UV 量化一致」的边做连通分量划分，按面积降序编号；`sharedTexel=true` 表示该岛与其他岛共用贴图像素（改图会连带生效）。

### 2. `uv.lookup` — UV 坐标反查（修复 v24 被错路由到屏幕拾取的问题）
入参：`slot`（可省）、`u`、`v`、`limit`（≤128）。
返回：`count`、`candidates[{ faceIndex, prim, slot, tex, islandId, sharedTexel, area3d, normal, point, distance, facing, bary }]`，按朝向→面积→距离排序；无命中返回 `E_STATE`。
用途：给定贴图上任意 UV 点，确认它落在哪个三角面、哪个岛、是否朝镜头，配合 `texture.probe`/`texture.edit` 做精确改图。

### 3. `texture.probe` — 回读贴图像素
入参：`slot`、`layer`（默认 `0`=合成图；`>=1` 为单层；支持 `"active"`）、`points:[{u,v}|{x,y}|[x,y]]`（或顶层 `u/v/x/y`）、可选 `rect:{u,v,uw,vh}` 或 `{x,y,w,h}`。
返回：`samples[{u,v,x,y,inside,hex,hexa,rgba}]` 与 rect 统计（`mean/min/max/opaque`）。

### 4. `texture.stats` — 贴图/图层统计
入参：`slot`、`layer`；返回尺寸、`pixels`、`nonTransparent`、`opaque`、`alphaCoverage`、`maxAlpha`、`meanVisible`、`hash`（可用于改动前后对比校验）。

### 5. `texture.edit` — 直接按贴图坐标绘制（不走屏幕笔刷，不串槽位）
入参：`slot`、`layer`（默认 `"active"`，必须 ≥1，底图 0 拒绝；层不存在会自动新增）、`ops:[{op|type, ...}]`、可选 `space:"uv"|"px"`（默认 `"px"`；uv 模式下坐标/宽高按 W/H 归一化，半径按 W，线宽与字号保持像素）。
支持的 op：
- `rect` / `roundrect` / `box`：`x,y,w,h`（也认 `width/height`）、`fill/color`、`radius`、`stroke`、`strokeWidth`
- `line` / `polyline`：`points` 或 `x1,y1,x2,y2`、`color/stroke`、`width`、`closed`
- `polygon` / `poly`
- `circle` / `ellipse` / `dot`：`cx,cy,r` 或 `rx,ry`、`fill`、`stroke`
- `text`：`text,x,y,size,font`（默认 Microsoft YaHei）、`bold`、`italic`、`color`、`align`（left/center/right）、`outline`、`outlineWidth`
- `image` / `paste`：`imageData/dataUrl/pngBase64/base64/path/file` + `x,y,w,h,rotation,opacity`
- `clearrect` / `erase` / `eraseRect`
- `replaceColor` / `recolor`：`from,to,tolerance,x,y,w,h,blend`
颜色支持 `#RGB/#RRGGBB/#RRGGBBAA`、颜色名、`[r,g,b(,a)]`、`{r,g,b,a}`。
返回：`applied, slot, layer, width, height, changedPx, bbox:[x0,y0,x1,y1], hash[, warnings]`，并自动刷新渲染、图层与撤销栈。

### 6. `texture.verify` — 改完贴图自动验证
入参：`slot`、`layer`（默认 `0` 合成图，可 `"active"`）、`checks:[{u,v|x,y,expect:"#RRGGBB",tolerance,name}]`、可选 `screenPoints:[{x,y,expectSlot?,expectTexture?,tolerance?}]`。
返回：`verified`、`passed`、`failed`、`checks[{actual,expect,maxDelta,pass,...}]`、`screenResults[{pickSlot,u,v,texel,textureHex,pass}]`。
说明：`screenPoints` 走真实 3D 屏幕拾取 → UV → 合成贴图像素比对，可同时验证「贴图改对了」和「模型上确实拾取到了该颜色」。

### 7. `texture.get` 增强
新增 `omitData` 参数；返回同时包含 `dataUrl` 与 `dataURL`（均为合成图）。读取单层请用 `texture.probe/stats` 的 `layer` 参数。

### 8. `stroke3` 槽位修复（对齐 perf141）
目标槽位固定为显式 `slot` 参数或当前激活槽位；屏幕点拾取到其他槽位时跳过并计入 `skipped`，不再自动换槽（v24 炮室笔画串到炮盾槽位 3 的问题已修）。`tool` 可选 `brush/eraser/blur/...`。单点全部命中非目标槽时返回 `E_PICK`。返回增加 `slot/skipped/segments/points`。

### 9. 导出增强
- `export3d.folder` / `export3d.zip`：`folder` 参数支持 `folder/folderName/name`，`root` 支持 `root/outDir/dir`。
- 导出目录内额外生成 `export-report.json`：`tool`（涂装工坊桌面原生版 v25）、`folder`、`exportedAt`、`model`、`modelPath`、`slots[{index,name,width,height}]`、`files[{name,bytes}]`、`totalBytes`；动作返回多一个 `report` 字段。
- `export3d.zip` 的 `path` 若误传目录会自动回退为 `<root>/<folder>.zip`。


### 10. `uv.islands3d` — 3D 化 UV 岛查询（v26）
入参：`slot`（槽位序号/贴图名，可省=全部槽位）。
返回：`slots[{slot, slotName, islands:[{islandId, faces, area3d, areaPct, normal:[x,y,z], center:[x,y,z], bbox3d:[xmin,ymin,zmin,xmax,ymax,zmax]}]}]`。
用途：投影前先看清每个槽位里哪些 UV 岛是可见大面、哪些是遮挡件（如 SU-100 槽位 2 共 1821 岛，轮盘区左右各约 110 岛，储物箱排 island 10 遮挡炮室下部）。

### 11. `point.pickInfo` — 屏幕点 3D 拾取信息（v26）
入参：`x, y`（屏幕像素）。
返回：`ok, x, y, slot, slotName, triIndex, islandId, u, v`；未命中返回 `ok:false, code:"E_PICK"`。
用途：多视角采样时直接确认「这个屏幕点 → 哪个槽位/三角面/UV 岛/UV 坐标」，是 3D 多槽位投影的定位入口。

### 12. `paint.project3d` — 3D 多视图/多槽位/UV 岛约束正交投影（v26 核心）
入参：
- `views:[{ path | pngBase64 | imageData | dataUrl, dir:[x,y,z]|"left"/"right"/"top"/"front"/"back", hAxis:"x"|"y"|"z", vAxis:"x"|"y"|"z", hMin/hMax/vMin/vMax（默认模型包围盒；设计稿带画布 pad 时必须含 pad，才能像素对齐）, flipH, flipV, threshold（默认 0.15：面法线与视图方向点积阈值）, priority, sample }]`
- `slot`：槽位序号/贴图名，或 `"all"` 全槽位
- `islands`：`[{slot, islandId}]` 或 `[int]` 或 `islandIds`（只投这些 UV 岛；省略=该槽位全部岛）
- `layer`：`0`=活动层 / `>=1` 指定层
- `dryRun`、`baseColor`、`minIslandAreaPct`、`minTriArea`
返回：`ok, applied, dryRun, spillPx（结构恒 0）, projectedInsideTargetOnly:true, elapsedMs, views, perSlot[{slot, slotName, width, height, layer, faces, facesSkipped, facesNoView, texels, writtenTexels, changedPx, spillPx, bbox, hash}]`。
说明：按 3D 法线选视图 → 世界坐标正交光栅化 → 只写入选中的 UV 岛/三角面 → 按当前活动层 source-over 写入图层。投影范围包含 `hMin/hMax/vMin/vMax` 与模型 bbox 对齐；SU-100 实测 10 步合计约 1.4s。**必须配合 `uv.islands3d` / `point.pickInfo` 选可见岛，文字/角色卡只投连续干净大岛，复杂面只投无文字大图形，旋转件从全岛投影排除后单独低阈值侧投**。

### 13. `texture.cleanupOutside` — 清理 UV 岛外溢出并审计（v26）
入参：`slot`、`layer`（默认 0；涂装一般传 1）、`islands:[int | {slot,islandId}]`（要保留的 UV 岛，必须传；省略返回 E_PARAM）、`dryRun`。
返回：`ok, slot, slotName, layer, dryRun, applied, allowedTexels, insideChangedPx, spillPxBefore, restoredPx, spillPx, bbox, hash`。
说明：按选中 UV 岛恢复底图（清掉图层 1 在岛外的底漆/溢出）。整层填底漆后 `spillPxBefore` 会很大，实跑 `dryRun:false` 后再 `dryRun:true` 应为 `spillPxBefore:0, spillPx:0` 才是可交付证据。

### 14. `texture.verify` 跨槽位 screenPoints 扩展（v26）
`screenPoints:[{x, y, expectSlot?, expectIsland?, expectTexture?, tolerance?}]`；返回 `screenResults[{pickSlot, pickSlotName, pickIsland?, triIndex, u, v, texel, textureHex, pass, ...}]`。用于验证屏幕点命中指定槽位/UV 岛且颜色符合期望，防跨槽串色。

## 四、150 个动作分组

| 模块 | 动作 |
| --- | --- |
| session | ping / schema / direction / state / snapshot / wait / batch / pause / resume / journal / cache / tab.set |
| job | start / status / list / wait |
| legal | legal.accept |
| model | state / demo / focus / resetView / standardView / camera.get / camera.set / cockpit.detect / cockpit.view / camera.focus / view.set / shared.set / clearPaint / geometry / slot.set |
| view | shot / overlay.set / uvToScreen / screenToUv |
| vehicle / template | vehicle.list / vehicle.apply / vehicle.status / template.fromModel / template.state / template.load |
| skin | skin.settings.set / skin.slots.set |
| 绘制 / 贴图 | tool3.select / color3.set / brush3.set / stroke3 / region.select / region.info / region.fill / region.clear / canvas.applyGenerated / canvas.clear3D / texture.get / texture.probe / texture.stats / texture.edit / texture.verify / texture.cleanupOutside / point.pick / point.pickInfo / uv.islands / uv.lookup / uv.islands3d |
| 图层 / 历史 | layer3.list / add / duplicate / delete / select / update / fill / clear / move / merge / history.state / undo3D / redo3D |
| 贴花 | decal.library.list / decal.preset.list / decal.library.select / decal.library.import / decal3.stamp / list / select / update / place / fitToIsland / align / delete / duplicate / flip / placeBatch |
| 刻蚀 / 材质 / 做旧 | etch3.state / set / stamp / line / weather3.apply / material3.set / reset |
| 导出 | folder.name.get / set / clear / export3d.folder / export3d.zip / export.zip / export.dds / export.ddsBlk / export.blk / export.png / project.export |
| 2D 贴画（贴画页） | board.state / reset / tool.set / color.set / brush.set / stroke / undo / clear / decal.list / place / select / update / delete / text.stamp / layer.list / add / select / visible / clear / export.zip / export.folder / export.dds / export.ddsBlk |
| 自动保存 / 坐标 / 诊断 | autosave.state / save / restore / drop / set / coord.screenOfUV / coord.uvOfScreen / coord.boardDocToScreen / coord.boardScreenToDoc / diag.errors / diag.journal / diag.lastToast |
| 图形 / 几何 | graphics.render / paint.project / paint.project3d / geom.fitRect |

## 五、推荐调用顺序（贴图精修流程）

### A. 3D 多槽位/UV 岛投影流程（v26 推荐，防跨面碎片）
1. `session.ping`（应返回 `native-2.0-v26`）→ `session.schema`。
2. `session.direction` 取默认涂装设计定向，读第 20、21 章零碎片硬规则。
3. `uv.islands3d {"slot":"all"}` 记录各槽位岛的 3D bbox/中心/法线/面积；用 `point.pickInfo` 多视角采样确认可见主面岛与遮挡件岛。
4. 按模型包围盒 + 画布 pad 生成世界坐标正交设计稿（侧/顶/前/轮盘分开；文字角色卡只放连续干净主面设计稿，复杂面只放无文字大图形）。
5. `paint.project3d` 分步投影：侧视主面白名单 → 顶/前（`islands` 剔除轮盘区）→ 炮管/炮盾所在槽位 → 轮盘最后单独侧投（threshold 0）。每步核对 `spillPx=0`。
6. `texture.cleanupOutside {"slot":2,"layer":1,"islands":[...全部岛...],"dryRun":false}` 实清，再 `dryRun:true` 确认 `spillPxBefore=0, spillPx=0`（槽位 3 同理）。
7. `texture.verify` 跨槽位 screenPoints + `view.shot` 拍左右正侧/前 45°/后 45°/后上追尾/顶/正前/近景，逐张放大确认无碎片、无漏画。
8. `export3d.folder` / `export3d.zip` 导出。

### B. 贴图精修流程

1. `session.ping` → `session.schema` 确认版本与动作。
2. `session.direction` → 取默认涂装设计定向。
3. `model.state` → 看槽位/尺寸；`uv.islands {"slot":"su_100_body_c","sort":"area"}` 找目标岛，记录 `u0,v0,u1,v1`。
4. `uv.lookup {"slot":2,"u":0.0865,"v":0.44}` 确认该 UV 对应的三角面与岛（避免改到共用像素）。
5. `texture.edit {"slot":2,"layer":1,"ops":[{"op":"rect",...},{"op":"text",...},{"op":"image","path":"..."}]}` 写入设计。
6. `texture.probe` / `texture.stats` / `texture.verify` 回读单层与合成图，比对颜色与 hash；再 `view.shot` 看 3D 实机效果。
7. `export3d.folder {"folderName":"ussr_su_100_1945_皮肤名"}` → 检查 `export-report.json` → `export3d.zip`。

### 调用示例
```json
{"action":"uv.islands","slot":"su_100_body_c","sort":"area","limit":8}
{"action":"uv.lookup","slot":2,"u":0.0865,"v":0.44,"limit":3}
{"action":"texture.edit","slot":2,"layer":1,"ops":[
  {"op":"rect","x":100,"y":100,"w":300,"h":120,"fill":"#8FDCCB","radius":24,"stroke":"#2F3438","strokeWidth":8},
  {"op":"text","text":"千夏 CHINATSU","x":110,"y":125,"size":52,"color":"#FFFFFF","outline":"#2F3438","outlineWidth":6}
]}
{"action":"texture.verify","slot":2,"layer":1,"checks":[
  {"x":390,"y":205,"expect":"#8FDCCB","tolerance":4,"name":"mint"}
],"screenPoints":[{"x":735,"y":675,"expectSlot":2,"expectTexture":"#8FDCCB","tolerance":80}]}
{"action":"export3d.folder","folderName":"ussr_su_100_1945_千夏_午后茶歇","root":"..."}
```

## 六、保留的旧版扁平动作

`state`、`load_model`、`load_demo`、`set_tool`、`set_color`、`set_brush`、`stroke`、`fill`、`undo`、`redo`、`effect`、`select_slot`、`layer_*`、`select_rect`、`select_clear`、`mask_*`、`decal_load`、`decal_rot`、`decal_flip`、`decal_tint`、`view`、`fit`、`orbit`、`wire`、`symmetry`、`render`、`export_png`、`export_folder`、`save_project`、`load_project`、`etch_text`、`region_*`、`flood_fill` 等。

## 七、实现说明与已知限制（如实说明，不伪造）

- v26 `paint.project3d` 的 `spillPx` 只在 `islands` 白名单内写入，结构上恒 0；但整层填底漆（`texture.edit` 全图 rect）仍会产生岛外像素，交付前必须 `texture.cleanupOutside` 清理并审计。

- `decal3.stamp`：桌面内核 `wt_decal_place_add` 仍是图集矩形落点，遇到多岛/重叠 UV 的模型会碎裂；复杂模型请优先用 `texture.edit` 的 `image` op 直接按图集 UV 精确贴图（v25 实测稳定）。
- `uv.islands`：按同槽位「顶点位置 + UV 量化一致」的边连通划分，非流形/碎岛模型会产生大量小岛（SU-100 车身 1821 个），属模型 UV 实情。
- `decal3.fitToIsland` 仍按槽位保守尺寸适配并标注 `approximate:true`。
- `template.fromModel`：优先用本机 `data\templates\gen\` 或内置模板匹配当前模型；没有模板时明确报错，不伪造 BLK。
- `model.cockpit.detect`：按槽位名是否包含 inside/cockpit/interior/cabin 启发式判断，返回 `method:"slot-name-heuristic"`。
- `etch3.line`：用端点间采样小圆点掩码刻蚀近似直线刻痕。
- `weather3.apply`：soot 映射为 rust 类噪声、chip 映射为 scratch 类噪声并如实标注 `kind`。
- `session.pause` 后除只读动作外返回 `E_PAUSED`，直到 `session.resume`。
- `session.batch` 支持 `ifRev`（`E_CONFLICT`）、`snapshotBefore`、`rollbackOnError`（失败自动恢复快照并返回 `rolledBack:true`）、`stopOnError`。
- 尚未从 perf141 移植：导出面板新布局、迷彩图缩放 20~200%、贴花选中角标、刻字并入落点列表、2D 贴画页的自动化初始化（`board.*` 需先在界面打开贴画页）。