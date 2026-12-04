"use strict";

const project = { id: "CIP-L02", name: "清洗站改造", stage: "现场验收", revision: "R03", local: "C:\\DeskBox\\CIP-L02" };
const routes = [
  ["home","工程驾驶舱","⌂","工作"], ["desktop","智能桌面","▤","工作"], ["projects","项目中心","▣","工作"],
  ["ai","AI 工程中心","✧","工作"], ["search","工程知识库","⌕","工作"],
  ["tia","PLC Studio","⊞","工程"], ["dcs","DCS Studio","≋","工程"], ["validation","验证中心","✓","工程"],
  ["incidents","现场工程","△","工程"], ["automation","自动化中心","⇉","工程"],
  ["mobile","移动协同","▯","连接与设置"], ["settings","系统设置","⚙","连接与设置"]
];
const files = [
  ["目录","工程导出","现场验收原始导出","12-03 09:37",""],
  ["目录","验证证据","FAT 与 OQ 附件","12-03 08:42",""],
  ["DOCX","CIP_URS_R03.docx","清洗站用户需求","12-03 09:32","86 KB"],
  ["XLSX","IO_List_R03.xlsx","设备点表与量程","12-03 09:27","124 KB"],
  ["SCL","FB_AnalogMonitor.scl","模拟量监视块","12-03 09:18","4 KB"],
  ["AML","CIP_Hardware.aml","离线硬件拓扑","12-03 09:14","281 KB"],
  ["FHX","CIP_Logic_R03.fhx","DeltaV 工程导出","12-03 09:11","2.4 MB"],
  ["PDF","FAT-07_Review.pdf","压力信号验收证据","12-03 08:36","1.2 MB"]
];

function button(label, action = "example", extra = "") {
  return `<button type="button" data-action="${action}" ${extra}>${label}</button>`;
}
function link(label, action = "toggle-right") { return button(label, action, 'class="link"'); }
function go(label, route, primary = false) {
  return `<a class="button ${primary ? "primary" : ""}" href="${routeLink(route)}">${label}</a>`;
}
function tag(label, style = "") { return `<span class="tag ${style}">${label}</span>`; }
function progress(value) {
  return `<span class="progress" aria-label="进度 ${value}%" role="progressbar" aria-valuenow="${value}"><i style="--progress:${value}%"></i></span>`;
}
function actions(...controls) { return '<div class="actions">' + controls.join("") + "</div>"; }
function section(title, content, more = "") {
  return `<section class="section"><div class="section-head"><h2>${title}</h2>${more}</div>${content}</section>`;
}
function table(columns, rows, footer = "", selected = -1) {
  const heading = columns.map(column => `<th scope="col">${column}</th>`).join("");
  const records = rows.map((row,index) => `<tr ${index === selected ? "data-selected" : ""}>
    ${row.map(cell => `<td>${cell}</td>`).join("")}</tr>`).join("");
  return `<div class="table-scroll"><table><thead><tr>${heading}</tr></thead><tbody>${records}</tbody></table>
    ${footer ? `<div class="table-footer">${footer}</div>` : ""}</div>`;
}
function metrics(records) {
  return '<div class="metrics">' + records.map(([value,label,note,style]) =>
    `<div class="metric ${style || ""}"><small>${label}</small><strong>${value}</strong><small>${note}</small></div>`).join("") + "</div>";
}
function list(items) {
  return '<ul class="list">' + items.map(([title,detail,value]) =>
    `<li><div><strong>${title}</strong><small>${detail}</small></div><span class="caption">${value}</span></li>`).join("") + "</ul>";
}
function timeline(records) {
  return '<ol class="timeline">' + records.map(([title,time,note]) =>
    `<li><small>${time}</small><strong>${title}</strong><p>${note}</p></li>`).join("") + "</ol>";
}
function callout(title, message, style = "") {
  return `<div class="callout ${style}"><strong>${title}</strong>${message}</div>`;
}
function pane(title, side, content) { return { title, side, content }; }
function tabs(labels, selected = 0, handlers = []) {
  return '<div class="tabs" aria-label="视图">' + labels.map((label,i) =>
    button(label, handlers[i] || "example", i === selected ? 'aria-current="true"' : "")).join("") + "</div>";
}
function formInput(verb, placeholder, kind, value = "") {
  return `<form class="actions" data-form="${kind}"><input aria-label="${verb}" name="q" placeholder="${placeholder}" value="${value}" autocomplete="off">
    <button type="submit">${verb}</button></form>`;
}
function details(rows) {
  return '<dl class="detail-grid">' + rows.map(([key,value]) =>
    `<div><dt>${key}</dt><dd>${value}</dd></div>`).join("") + "</dl>";
}
function tree(items, selected = 0) {
  return '<ul class="tree">' + items.map(([label,action],i) =>
    "<li>" + button(label, action, i === selected ? 'aria-current="true"' : "") + "</li>").join("") + "</ul>";
}
function two(left,right) { return `<div class="grid-2">${left}${right}</div>`; }
function stageStrip() {
  const records = [["URS","已批准",100],["设计确认","已确认",100],["FAT","11 / 12 项",92],["SAT","6 / 12 项",50],["OQ","3 / 16 项",19]];
  return '<ol class="stage-grid">' + records.map(([label,state,value],i) =>
    `<li class="${i === 3 ? "active" : ""}"><strong>${label}</strong><small>${state}</small>${progress(value)}</li>`).join("") + "</ol>";
}
function launcherStrip() {
  return '<div class="launchers">' + [
    ["TI","TIA Portal","PLC 资料"], ["WC","WinCC","HMI 项目"], ["DV","DeltaV","DCS 组态"], ["KP","Kepware","通信配置"]
  ].map(([icon,name,hint]) => button(
    `<span class="launch-icon" aria-hidden="true">${icon}</span><span><strong>${name}</strong><small>${hint}</small></span>`,
    "software", `data-app="${name}"`)).join("") + "</div>";
}
const excerpt = `<div class="doc-preview"><h3>§3.2 压力信号</h3>
  <p><mark>PT-204</mark> 对应清洗供压的离线趋势记录。输入工程量按 <strong>0.00–6.00 bar</strong> 显示。</p>
  <p>验收复核仪表铭牌与 IO 清单一致性，确认页保留记录人和采样时间。</p>
  <p class="caption">CIP_URS_R03.docx · 第 12 页 · R03</p></div>`;
function home() {
  const queue = table(["任务","状态","截止","模块"], [
    [link("复核 PT-204 量程和单位") + ' <small>T-027</small>',tag("待办"),"今日 14:30","现场验收"],
    ["比对清洗循环 FHX 导出版本",tag("进行中","accent"),"今日 16:00","控制系统"],
    ["回看 FAT-07 执行证据",tag("待审核","warn"),"明日 09:00","制药验证"],
    ["交接清洗站资料及图纸",tag("待办"),"12-07 11:00","工程资料"]
  ], "<span>当前项目</span><span>4 项</span>", 0);
  return {
    kicker: "工作台 / 今日", subtitle: "12 月 3 日 · 现场验收 · 清洗站改造",
    actions: actions(go("智能桌面","desktop",true),button("最近动态","toggle-right")),
    main: section("工程软件",launcherStrip()) +
      metrics([["4","待办与审核","今日到期 2 项"],["72%","交付进度","SAT 正在进行"],["3","未关闭问题","待处理 1 项","warn"],["20 / 26","RTM 覆盖","6 项待补证据"]]) +
      two(section("今日与近期任务",queue,go("打开项目","projects")),section("最近打开的工程文件",
        list(files.slice(2,6).map(([,name,purpose,time]) => [name,purpose,time])),go("工程知识库","search"))) +
      section("验证阶段",stageStrip()),
    right: pane("项目动态","right",timeline([
      ["PT-204 仪表记录更新","09:37","新增一份现场复核证据。"],
      ["IO List R03 已归档","09:27","AO-204 行增加工程单位。"],
      ["FAT-07 待复核","08:42","验证记录及关联图纸可查看。"],
      ["工程范围切换至 CIP-L02","08:16","当前工作路径已更新。"]
    ]) + callout("当前任务 T-027","复核 PT-204 量程和单位。"))
  };
}
function desktop(variant) {
  const grid = '<div class="files-grid">' + files.map(([kind,name,desc],i) => button(
    `<span class="doc-symbol ${kind === "目录" ? "folder" : ""}" aria-hidden="true">${kind === "目录" ? "" : kind}</span>
      <span><strong>${name}</strong><small>${desc}</small></span>`,
    "desktop-source",`data-file="${i}" ${i === 2 ? 'aria-current="true"' : ""}`)).join("") + "</div>";
  const rows = table(["","文件 / 目录","说明","修改时间","大小"],files.map(([kind,name,desc,date,size],i) =>
    [`<input type="checkbox" aria-label="选择 ${name}">`,button(name,"desktop-source",`class="link" data-file="${i}"`),desc,date,size || "—"]),
    "<span>8 个条目</span><span>Enter 打开 · F2 重命名</span>",2);
  return {
    kicker: "工作台 / 文件", subtitle: "本地与项目目录",
    actions: actions(button("目录和分类","toggle-left"),button("文件详情","toggle-right"),go("工作区偏好","settings")),
    left: pane("目录和分类","left",tree([
      ["桌面","desktop-mode-b"],["清洗站改造 · CIP-L02","desktop-mode-a"],["└ 工程导出","desktop-back"],["└ 验证证据"],
      ["最近打开"],["待归类"],["已隐藏"]
    ],1)),
    right: pane("选中文件","right",'<div data-file-detail></div>'),
    main: `<div class="section"><div class="actions">${button("工程模式","desktop-mode-a",'aria-pressed="true"')}
      ${button("桌面模式","desktop-mode-b")}<span class="push"></span>${formInput("筛选","在当前目录中筛选","desktop-filter")}</div>
      <div class="folder-title">${button("返回","desktop-back",'class="ghost"')}${button("上一级","desktop-back",'class="ghost"')}
      <span class="mono" data-desktop-location>工作区 › CIP-L02 › 项目目录</span></div>
      <div class="toolbar">${button("列表","desktop-table",variant === "b" ? 'aria-pressed="true"' : "")}
      ${button("网格","desktop-grid",variant === "a" ? 'aria-pressed="true"' : "")}
      ${button("紧凑","desktop-compact")}${button("排序")}${button("新建")}<span class="push"></span><small>项目工作区 · 8 个条目</small></div>
      <div data-files-table ${variant === "a" ? "hidden" : ""}>${rows}</div>
      <div data-files-tiles ${variant === "b" ? "hidden" : ""} style="margin-top:10px">${grid}</div>
      <div data-folder-sample hidden class="doc-preview"><h3>目录内容预览</h3>
        ${list(files.slice(3,7).map(([kind,name,purpose]) => [name,purpose,kind]))}</div></div>
      ${section("工程软件",launcherStrip())}${section("最近打开",list(files.slice(2,4).map(([,name,purpose,time]) => [name,purpose,time])))}`
  };
}
function projectCenter() {
  const rows = [
    ["CIP-L02","清洗站改造","现场验收","R03",72,"今日 09:37"],
    ["WFI-S01","纯水回路检修","调试","R01",54,"12-02 14:20"],
    ["PKG-V03","灌装线配套","设计确认","R02",31,"12-01 16:42"]
  ];
  return {
    kicker: "项目 / 目录", subtitle: "当前项目 CIP-L02 · 文件、任务与工程权限共用此范围",
    actions: actions(button("当前项目详情","toggle-right"),button("新增项目","example",'class="primary"')),
    main: section("项目目录",'<div class="toolbar">' + formInput("筛选","项目编号、负责人或阶段","example") +
      button("全部阶段") + button("仅显示我的项目") + "</div>" + table(["项目","阶段","版本","交付","更新"],
      rows.map(([id,name,stage,rev,pct,date]) => [link(name) + '<br><small class="mono">' + id + "</small>",tag(stage),rev,pct + "%" + progress(pct),date]),
      "3 个项目 · 按更新时间",0)) +
      section("CIP-L02 项目进度",stageStrip()) +
      section("交付节点",list([
        ["SAT 清洗供压复核","量程、铭牌及现场记录齐备后进入审核","12-07"],["OQ 启动与报告","按 RTM 完成测试证据关联","12-14"]
      ])),
    right: pane("已选项目","right", '<h3>清洗站改造</h3>' + tag("现场验收","accent") +
      details([["项目编号","CIP-L02"],["当前修订","R03"],["负责人","工程组"],["数据范围","项目目录"]]) +
      '<p class="mono caption break">' + project.local + "</p>" + go("打开工作区","desktop",true))
  };
}

const scl = [
  '<span class="kw">FUNCTION_BLOCK</span> FB_AnalogMonitor', '<span class="kw">VAR_INPUT</span>',
  '    RawValue : Int;', '    EU_Low   : Real := 0.0;', '    EU_High  : Real := 6.0;',
  '<span class="kw">END_VAR</span>', '<span class="kw">VAR_OUTPUT</span>', '    MeasuredBar : Real;',
  '<span class="kw">END_VAR</span>', '<span class="kw">BEGIN</span>',
  '    <span class="comment">// 工程资料中的演示量程映射</span>',
  '    <span class="tag-name">MeasuredBar</span> := EU_Low + (INT_TO_REAL(RawValue) / 27648.0)',
  '                   * (EU_High - EU_Low);',
  '<span class="kw">END_FUNCTION_BLOCK</span>'
];
const fhx = [
  '<span class="kw">MODULE</span> NAME="CIP_SUPPLY_MONITOR" {', '  OBJECT_TYPE="CONTROL_MODULE"',
  '  DESCRIPTION="CIP supply pressure display"', '  <span class="tag-name">PARAMETER</span> NAME="PV_SCALE" {',
  '      LOW=0.00', '      HIGH=6.00', '      EU="bar"', '  }',
  '  <span class="tag-name">ATTRIBUTE</span> NAME="SOURCE_TAG" VALUE="PT-204"',
  '  <span class="tag-name">ATTRIBUTE</span> NAME="REVISION" VALUE="R03"', '}'
];
function editor(file, lines, highlight) {
  return `<div class="editor"><div class="horiz-label"><span class="mono">${file}</span><span>离线导出副本 · 只读</span></div>
    <ol class="code-list">${lines.map((line,index) => `<li class="${index === highlight ? "highlight" : ""}"><code>${line}</code></li>`).join("")}</ol></div>`;
}
function tia() {
  const nav = [["程序","tia-code"],["变量","tia-tags"],["硬件组态","tia-hardware"],["网络拓扑","tia-network"]];
  const panels = [
    editor("FB_AnalogMonitor.scl",scl,11),
    table(["工程 Tag","变量","源","工程单位"],[["PT-204","MeasuredBar","IO_List_R03.xlsx / 48","bar"]]),
    table(["位置","设备","源文件"],[["槽 1","CPU 1512SP","CIP_Hardware.aml"],["槽 4","模拟输入模块","CIP_Hardware.aml"]]),
    list([["CIP_PLC01 → CIP_ET200","离线拓扑连接","CIP_Hardware.aml"]])
  ];
  return {
    kicker: "工程 / Siemens", subtitle: "CIP_PLC01 · S7-1500 · 读取离线导出",
    actions: actions(button("工程树","toggle-left"),button("对象与来源","toggle-right"),button("选择导出资料","example",'class="primary"')),
    left: pane("CIP-L02 工程树","left",formInput("定位","对象或 Tag","tia-object") + tree([
      ["⌄ CIP_PLC01"],["　⌄ 程序块"],["　　FB_AnalogMonitor","tia-code"],["　　DB_CIPStatus"],
      ["　⌄ PLC 变量","tia-tags"],["　　PT-204 · INT","tia-tags"],["硬件组态","tia-hardware"],["网络拓扑","tia-network"]
    ],2)),
    right: pane("对象检查器","right",details([["对象","FB_AnalogMonitor"],["数据类型","Real"],["信号","PT-204"],["工程范围","CIP-L02"]]) +
      callout("当前工程已绑定","CIP-L02 · 离线导出 · R03") +
      section("来源",list([
        ["FB_AnalogMonitor.scl","量程映射","第 11–13 行"],["IO_List_R03.xlsx","PT-204 映射","第 48 行"],["CIP_URS_R03.docx","设计依据","§3.2"]
      ]))),
    main: `<div class="chat-state"><div class="legend">${tag("离线副本","accent")}${tag("R03")}</div><small>程序块 / FB_AnalogMonitor</small></div>
      <div class="section">${tabs(nav.map(item => item[0]),0,nav.map(item => item[1]))}
      ${panels.map((body,index) => `<div data-tia-panel="${nav[index][1]}" ${index ? "hidden" : ""}>${body}</div>`).join("")}</div>` +
      section("离线检查",table(["结果","定位","来源"],[
        [tag("通过","good") + " 供压量程匹配","PT-204 · 0.00–6.00 bar","IO_List_R03.xlsx / 48"],
        [tag("待复核","warn") + " 铭牌照片待核对","INC-024","现场事件记录"]
      ]),go("打开现场事件","incidents")) +
      section("引用",list([["DB_CIPStatus / SupplyPressure","读取 FB_AnalogMonitor.MeasuredBar","程序引用"]]))
  };
}
function dcs() {
  return {
    kicker: "工程 / Emerson", subtitle: "DeltaV FHX 结构化预览 · R03 组态导出",
    actions: actions(button("导出对象","toggle-left"),button("差异和来源","toggle-right"),button("选择 FHX 文件","example",'class="primary"')),
    left: pane("结构和模块","left",tree([["⌄ CIP 设备模块"],["　CIP_SUPPLY_MONITOR"],["　CIP_RINSE_PHASE"],
      ["⌄ IO 设备"],["　PT-204 输入"],["　FT-206 输入"],["警告与未识别内容"]],1)),
    right: pane("变化来源","right",details([["模块","CIP_SUPPLY_MONITOR"],["比较","R02 → R03"],["输入文件","CIP_Logic_R03.fhx"],["位置","第 614–624 行"]]) +
      callout("参数变化","PV_SCALE 上限由 4.00 改为 6.00 bar。")),
    main: `<div class="chat-state"><div class="legend">${tag("FHX 导出","accent")}${tag("R02 → R03")}</div><small>字符集 UTF-8</small></div>` +
      section("对象预览",editor("CIP_Logic_R03.fhx · CIP_SUPPLY_MONITOR",fhx,5)) +
      section("参数差异",table(["字段","R02","R03","来源"],[
        ["PV_SCALE.HIGH","4.00 bar","6.00 bar","FHX / 619"],["PV_SCALE.EU","bar","bar","FHX / 620"],
        ["SOURCE_TAG","PT-204","PT-204","FHX / 622"]
      ],"<span>1 个变化</span><span>2 个字段一致</span>",0))
  };
}
function validation() {
  return {
    kicker: "验证 / 需求追踪矩阵", subtitle: "CIP-L02 · 需求、执行、证据与偏差",
    actions: actions(button("证据和审核","toggle-right"),button("导出追踪矩阵","example",'class="primary"')),
    right: pane("REQ-023 · 关联记录","right",callout("压力信号确认","设备铭牌、IO 清单和验证采样范围一致。") +
      timeline([
        ["需求","R03","CIP_URS_R03.docx / §3.2"],["试验","FAT-07","压力输入与显示范围"],
        ["证据","EVI-027","FAT-07_Review.pdf / 3"],["审核","待复核","量程原始记录附在 INC-024"]
      ])),
    main: metrics([["20 / 26","关联需求","6 项待补充"],["11 / 12","FAT 实际执行","1 项待复核"],["1","在途偏差","关联 INC-024","warn"]]) +
      section("需求追踪矩阵",'<div class="toolbar">' + button("全部需求","example",'aria-pressed="true"') +
      button("未覆盖") + button("待审核") + "</div>" + table(["需求","试验","证据","实际结果","审核状态"],[
        [link("REQ-023 压力信号"),"FAT-07","EVI-027 · PDF 3","0.00–6.00 bar",tag("待复核","warn")],
        ["REQ-021 模拟量来源","FAT-05","EVI-025 · PDF 6","源路径一致",tag("通过","good")],
        ["REQ-016 清洗供压趋势","FAT-03","EVI-021 · CSV","时间戳齐全",tag("通过","good")],
        ["REQ-011 低压记录","OQ-02","待关联","待执行",tag("未覆盖","warn")],
        ["REQ-009 仪表序列号","FAT-02","EVI-017 · XLSX","证书已关联",tag("通过","good")]
      ],"<span>最近 5 项</span><span>按需求编号排序</span>",0)) +
      section("验证阶段",stageStrip())
  };
}
function incidents() {
  const records = [
    ["INC-024","PT-204 铭牌量程待核对","调查中","仪表","12-03 09:14"],
    ["INC-021","阀门到位证据待补充","待处理","现场","12-02 16:20"],
    ["INC-019","交换机导出与设备清单不一致","调查中","自动化","12-02 15:06"],
    ["INC-017","冲洗流量记录时间偏差","已关闭","数据","12-01 14:18"]
  ];
  return {
    kicker: "现场 / 事件队列", subtitle: "关联设备、证据和项目问题",
    actions: actions(button("事件详情","toggle-right"),button("记录新事件","example",'class="primary"')),
    right: pane("INC-024 · 事件工作单","right",callout("INC-024 · 调查中","PT-204 铭牌量程待供应商复核。","warn") +
      details([["设备","PT-204"],["负责人","仪表组"],["关联任务","T-027"],["来源","FAT-07"]]) +
      section("取证时间线",timeline([
        ["读数核对","12-03 09:14","IO 清单修订 R03 的供压量程为 0–6 bar。"],
        ["供应商反馈待确认","12-02 16:33","保留原始报告附件和仪表记录。"],
        ["事件登记","12-02 15:58","FAT-07 现场复核新增记录。"]
      ]))),
    main: `<div class="chat-state"><div class="legend">${tag("待处理 1","warn")}${tag("调查中 2","accent")}${tag("已关闭 1","good")}</div><small>当前项目 CIP-L02</small></div>` +
      section("项目事件",'<div class="toolbar">' + formInput("查找","事件、设备或处理人","example") +
        button("全部状态") + button("关联仪表") + "</div>" +
        table(["事件 ID","问题","状态","负责组","最近更新"],records.map(([id,name,state,owner,time]) =>
          [id,link(name),tag(state,state === "已关闭" ? "good" : "warn"),owner,time]),"4 条事件",0)) +
      section("证据与关联",two(list([["FAT-07_Review.pdf","第 3 页 · 供压仪表","12-03 08:36"]]),
        list([["IO_List_R03.xlsx","第 48 行 · PT-204","12-03 09:27"]])))
  };
}
function ai() {
  return {
    kicker: "AI / 当前对话", subtitle: "当前项目 CIP-L02 · 附件、工具授权与实际回执",
    actions: actions(button("会话历史","toggle-left"),button("授权和回执","toggle-right"),button("新对话","new-chat",'class="primary"')),
    left: pane("会话与任务","left",formInput("查找","历史对话","example") + list([
      ["供压量程与验收依据","工程资料分析 · 09:41","当前"],["4–20 mA 工具计算","任务执行 · 09:26","已完成"],
      ["SAT 文件归档准备","日常聊天 · 昨天",""]
    ])),
    right: pane("项目上下文和执行","right",details([["范围","CIP-L02"],["模型","本地离线能力"],["附件","CIP_URS_R03.docx"],["外部模型","项目未授权"]]) +
      callout("工具回执示例",'<span class="mono">AI-RUN-0048</span> · 部分成功',"warn") +
      timeline([
        ["附件正文读取","成功 · step-01","第 12 页，§3.2 压力信号。"],["点表版本对照","拒绝 · step-02","另一项目附件不在授权范围。"]
      ]) + go("查看授权设置","settings")),
    main: `<div class="chat-state">
      ${actions(button("日常聊天","ai-mode",'data-mode="日常聊天"'),button("工程资料分析","ai-mode",'data-mode="工程资料分析" aria-pressed="true"'),
        button("任务执行","ai-mode",'data-mode="任务执行"'))}
      <div class="legend">${tag("本地读取","accent")}${tag("外部模型受限","warn")}</div></div>
      <div class="chat-thread" data-thread><div class="message user"><div class="who">你 · 09:41</div>
        <p>请查 PT-204 的显示量程，给出验收文档来源，并确认是否与另一项目的点表一致。</p></div>
      <div class="message"><div class="who">DeskBox · 附件正文摘录示例</div>
        <p>资料规定 PT-204 显示工程范围为 <strong>0.00–6.00 bar</strong>。验收要求保留仪表铭牌和 IO 清单一致性记录。</p>
        <p>${link("CIP_URS_R03.docx · 第 12 页 · §3.2")}</p>
        <div class="legend">${tag("部分成功","warn")}<small>AI-RUN-0048 · 另一项目的点表读取被拒绝。</small></div></div>
      <div class="message user"><div class="who">你 · 09:43</div><p>将仪表铭牌写入现场复核待办，先给我查看预案。</p></div>
      <div class="message"><div class="who">DeskBox · 任务预案示例</div><p>拟创建一条 CIP-L02 待办，引用 PT-204 和 FAT-07。</p>
        <div class="legend">${tag("等待确认","warn")}<small>AI-RUN-0049 · 任务仍在预览。</small></div>
        <p>${link("检查拟议内容")}</p></div></div>
      <form class="composer" data-form="chat"><label for="compose">工程资料分析</label>
        <textarea id="compose" rows="3" placeholder="询问当前项目，或拖入已授权附件"></textarea>
        <div class="actions">${button("添加附件")}${button("模型：本地","toggle-right")}
        <small>Enter 发送 · Shift + Enter 换行</small><span class="push"></span><button type="submit" class="primary">发送</button></div></form>`
  };
}

const hits = [
  ["CIP_URS_R03.docx","用户需求 · 第 12 页 · §3.2","PT-204 输入工程量按 0.00–6.00 bar 显示。","正文"],
  ["IO_List_R03.xlsx","设备点表 · 第 48 行","设备代号 PT-204，单位 bar，量程高点 6.00。","正文"],
  ["FAT-07_Review.pdf","验收证据 · 第 3 页","PT-204 量程与供压采样记录。","正文"],
  ["PT-204_Nameplate.jpg","验证证据 · 仪表铭牌","文件名匹配，正文待识别。","文件名"]
];
function knowledge() {
  return {
    kicker: "资料 / 本地检索", subtitle: "工程资料、文件名和正文可分开检索",
    actions: actions(button("目录和范围","toggle-left"),button("原文位置","toggle-right"),button("重建索引")),
    left: pane("资料目录","left",tree([
      ["当前项目 · CIP-L02"],["用户需求"],["项目资料"],["工程导出"],["验证和证据"],["收藏和标签"]
    ])),
    right: pane("文档命中","right",excerpt + go("继续问 AI","ai") + '<p class="caption">保留文件名、版本和实际原文位置。</p>'),
    main: `<div class="toolbar">${formInput("搜索","关键字、Tag 或文档名称","knowledge-search","PT-204")}
      ${button("文件名","knowledge-name")}${button("正文","knowledge-text",'aria-pressed="true"')}
      ${tag("当前项目 CIP-L02","accent")}<span class="push"></span><small data-hit-count>3 条正文命中</small></div>
      <div style="height:13px"></div>
      ${section("结果",`<ol class="source-list" data-search-results>${hits.map(([name,where,note,mode]) =>
        `<li data-kind="${mode}" ${mode === "文件名" ? "hidden" : ""}>
          <div class="chat-state"><div><h3>${link(name)}</h3><small>${where}</small></div>${tag(mode,"accent")}</div><p>${note}</p></li>`).join("")}</ol>`)}
      <div data-search-empty hidden>${callout("当前范围没有命中","换一个关键字，或检查文件类型和目录。")}</div>
      ${section("当前命中的原文",excerpt,go("AI 工程分析","ai"))}`
  };
}
function automation() {
  return {
    kicker: "自动化 / 工作流", subtitle: "清洗站验收证据汇总 · 已授权的本地资料",
    actions: actions(button("工作流列表","toggle-left"),button("节点权限","toggle-right"),button("查看预演","workflow-preview",'class="primary"')),
    left: pane("项目工作流","left",list([
      ["验收证据汇总","当前流程 · 连接 4 个节点","运行前复核"],["归档新导出资料","本地文件触发","已暂停"],
      ["每周进度报告","每周五 · 草稿","计划中"]
    ])),
    right: pane("节点 03 · 检查","right",details([
      ["输入","已授权的 FAT / SAT 目录"],["操作","只读清单与摘要"],["输出","项目草稿"],["执行策略","人工批准"]
    ]) + callout("资源范围",project.local + "\\验证证据") + button("查看预演","workflow-preview")),
    main: tabs(["流程","执行记录","触发条件"]) + '<div style="height:15px"></div>' +
      section("流程与依赖",`<div class="workflow"><div class="workflow-track">
      <div class="node"><h3>手动触发</h3><p class="caption">项目人员发起</p>${tag("当前项目")}</div><div class="arrow">→</div>
      <div class="node active"><h3>读取证据索引</h3><p class="caption">FAT / SAT</p>${tag("只读","accent")}</div><div class="arrow">→</div>
      <div class="node requires"><h3>核对来源</h3><p class="caption">缺失文件与版本</p>${tag("需确认","warn")}</div><div class="arrow">→</div>
      <div class="node"><h3>生成草稿</h3><p class="caption">待人工审核</p>${tag("本地输出")}</div></div>
      ${callout("预演范围","当前目录中读取工程证据及来源路径。草稿输出等待项目人员确认。")}</div>`) +
      section("最近执行",table(["回执","触发来源","实际阶段","状态","时间"],[
        ["WF-0182","手动","读取索引 → 核对来源",tag("等待确认","warn"),"12-03 09:39"],
        ["WF-0181","计划","生成交付草稿",tag("已完成","good"),"12-02 17:00"],
        ["WF-0180","文件触发","仅检查资料名与路径",tag("部分成功","warn"),"12-02 13:24"]
      ],"合成执行记录示例",0)) +
      '<p data-workflow-result hidden class="callout">设计预演显示 4 个有序节点。可写入阶段等待确认。当前未执行工作流。</p>'
  };
}
function mobile() {
  return {
    kicker: "协同 / 设备", subtitle: "设备授权、离线队列和同步冲突",
    actions: actions(button("权限详情","toggle-right"),button("配对设备","example",'class="primary"')),
    right: pane("设备授权预览","right",details([
      ["设备","现场组 iPhone"],["权限","记录与附件"],["项目范围","CIP-L02"],["最后同步","12-03 09:35"]
    ]) + callout("离线队列","1 条记录等待网络恢复。")),
    main: two(section("已配对设备",table(["设备","本地连接","权限","最后同步"],[
        [link("现场组 iPhone"),tag("已连接","good"),"现场记录","12-03 09:35"],
        [link("验证组 iPhone"),tag("离线","warn"),"证据上传","12-02 16:22"]
      ],"2 个示例设备",0)),
      section("当前同步",list([["局域网同步","CIP-L02 · 启用","1 个连接"],["离线提交","等待恢复网络","1 条"],["冲突","需要选择版本","1 条"]]))) +
      section("待解决冲突",`<div class="conflict"><h3>INC-024 在两台设备上被编辑</h3>
        <p>比较本机与移动端的描述和附件，再应用选定版本。</p><div class="actions">${button("比较版本")}</div></div>`) +
      section("同步活动",list([["新增仪表照片","现场组 iPhone · CIP-L02","09:35"],["草稿排队","验证组 iPhone · FAT-07","昨天"]]))
  };
}
function settings() {
  const fields = [
    ["外观模式","使用系统主题，或手动切换浅色和深色。",'<select aria-label="预览主题" data-theme-select><option value="system">跟随系统</option><option value="light">浅色</option><option value="dark">深色</option></select>'],
    ["默认桌面模式","重启后恢复选择。",'<select aria-label="默认桌面模式"><option>工程模式</option><option>桌面模式</option></select>'],
    ["默认视图","在智能桌面中切换。",'<select aria-label="默认视图"><option>列表</option><option>网格</option><option>紧凑</option></select>'],
    ["恢复分类栏","根据上次的展开状态恢复。",'<input aria-label="恢复分类栏" type="checkbox" checked>'],
    ["桌面接管","保留用户原有图标显示设置。",'<input aria-label="桌面接管" type="checkbox">'],
    ["数据目录","本地项目配置与历史记录。",'<code>DeskBox / data</code>']
  ];
  const menu = ["外观与桌面","项目和权限","AI 服务参数","文件和隐私","自动化","系统与诊断"];
  const form = '<div class="settings-form">' + fields.map(([title,hint,control]) =>
    `<div class="setting-row"><div><strong>${title}</strong><small>${hint}</small></div>${control}</div>`).join("") + "</div>";
  return {
    kicker: "系统 / 偏好", subtitle: "外观、桌面和项目权限",
    actions: actions(button("重置预览","reset-design"),button("应用预览偏好","example",'class="primary"')),
    main: `<div class="settings-columns"><nav class="settings-menu" aria-label="设置分类">
      ${menu.map((name,i) => button(name,"example",i === 0 ? 'aria-pressed="true"' : "")).join("")}</nav>
      <div>${section("外观与桌面",form)}${section("当前工程边界",callout("项目默认本地","CIP-L02 的工程资料限制在本机与当前项目，模型访问需要单独授权。"))}</div></div>`
  };
}

const screens = {home, desktop, projects: projectCenter, tia, dcs, validation, incidents, ai, search: knowledge, automation, mobile, settings};
