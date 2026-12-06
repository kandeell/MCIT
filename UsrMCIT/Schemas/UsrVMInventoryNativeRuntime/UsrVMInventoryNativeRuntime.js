// Client module (Module, not a Freedom UI page). No direct data writes.
define("UsrVMInventoryNativeRuntime", [], function() {
  "use strict";
  const statusNames = {
    Active: ["Active"], Provisioning: ["Provisioning", "Pending Provisioning"],
    Suspended: ["Suspended"], Terminating: ["Termination in Progress", "Term in Progress"],
    Terminated: ["Terminated"]
  };
  const statuses = ["All", ...Object.keys(statusNames)];
  const filterAttributes = ["InventorySearch", "InventoryEnvironment", "InventoryDateFrom", "InventoryDateTo", "InventoryStatus"];
  // Build the filter with the platform serializer, rather than handwritten DataService JSON.
  function nativeCriteria(terms, T = globalThis.Terrasoft) {
    if (!T?.createFilterGroup || !T?.createColumnFilterWithParameter) {
      throw new Error("Terrasoft filter API is not available in this shell.");
    }
    function build(items, any = false) {
      const group = T.createFilterGroup();
      group.rootSchemaName = "UsrVirtualMachine";
      group.logicalOperation = any ? T.LogicalOperatorType.OR : T.LogicalOperatorType.AND;
      for (const [key, term] of Object.entries(items)) {
        if (term.any) {
          group.add(key, build(term.any, true));
        } else {
          const type = term.value instanceof Date ? T.DataValueType.DATE_TIME : T.DataValueType.TEXT;
          const filter = T.createColumnFilterWithParameter(T.ComparisonType[term.op], term.path, term.value, type);
          if (term.value instanceof Date) filter.trimDateTimeParameterToDate = false;
          group.add(key, filter);
        }
      }
      return group;
    }
    const serialized = build(terms).serialize();
    const value = typeof serialized === "string" ? JSON.parse(serialized) : serialized;
    if (!value || typeof value.items !== "object") throw new Error("Unexpected native filter serialization result");
    return value;
  }
  const compare = (path, op, value) => ({path, op, value});
  // Never let Date.parse interpret a partial date (e.g. "11/2" as year 2001).
  function midnight(value, days = 0) {
    if (value === null || value === undefined || value === "") return {date:null, invalid:false};
    let date;
    if (value instanceof Date) {
      date = new Date(value.getTime());
    } else if (typeof value === "string") {
      const text = value.trim();
      if (!text) return {date:null, invalid:false};
      const iso = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
      const us = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(text);
      const match = iso ? [Number(iso[1]),Number(iso[2]),Number(iso[3])] : us ? [Number(us[3]),Number(us[1]),Number(us[2])] : null;
      if (match) {
        const [y,m,d] = match;
        date = new Date(0); date.setFullYear(y,m-1,d); date.setHours(0,0,0,0);
        if (y < 1753 || date.getFullYear()!==y || date.getMonth()!==m-1 || date.getDate()!==d) return {date:null,invalid:true};
      } else if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(text)) {
        const day = midnight(text.slice(0,10));
        if (day.invalid) return day;
        date = new Date(text);
      } else return {date:null,invalid:true};
    } else return {date:null,invalid:true};
    if (!Number.isFinite(date.getTime()) || date.getFullYear()<1753 || date.getFullYear()>9999) return {date:null,invalid:true};
    date.setHours(0,0,0,0); date.setDate(date.getDate()+days);
    if (date.getFullYear()>9999) return {date:null,invalid:true};
    return {date,invalid:false};
  }
  function criteria(values) {
    const [searchValue, envValue, fromValue, toValue, status] = values;
    const items = {};
    const search = typeof searchValue === "string" ? searchValue.trim() : "";
    const env = typeof envValue === "string" ? envValue.trim() : "";
    if (search) items.search = {any:{code: compare("UsrVMCode","CONTAIN",search), name: compare("UsrName","CONTAIN",search)}};
    if (env) items.environment = compare("UsrEnvironment","CONTAIN",env);
    const from = midnight(fromValue), to = midnight(toValue,1);
    if (from.invalid || to.invalid) return {terms:null,warning:"Enter a valid date (mm/dd/yyyy) or select it from the calendar."};
    if (from.date && to.date && from.date >= to.date) return {terms:null,warning:"Provisioned From must be on or before Provisioned To."};
    if (from.date) items.from = compare("UsrProvisionedOn","GREATER_OR_EQUAL",from.date);
    if (to.date) items.to = compare("UsrProvisionedOn","LESS",to.date);
    if (Object.prototype.hasOwnProperty.call(statusNames,status)) {
      items.status = {any:Object.fromEntries(statusNames[status].map((name,i)=>["status"+i,compare("UsrStatus.Name","EQUAL",name)]))};
    }
    return {terms:items,warning:""};
  }
  // Keep the last valid filter when a date is incomplete; don't show misleading results as newly filtered.
  const pending = new WeakMap();
  function scheduleCriteria(context) {
    clearTimeout(pending.get(context));
    revisions.set(context,(revisions.get(context)||0)+1);
    pending.set(context,setTimeout(()=>{
      pending.delete(context);
      refreshCriteria(context).catch(error=>console.error("[VM Inventory] Filter update failed",error));
    },300));
  }
  // Prevent an older async read from overwriting a newer filter selection.
  const revisions = new WeakMap();
  const applied = new WeakMap();
  async function refreshCriteria(context) {
    installStyle();
    clearTimeout(pending.get(context)); pending.delete(context);
    const rev = (revisions.get(context) || 0) + 1;
    revisions.set(context,rev);
    const values = await Promise.all(filterAttributes.map(key=>context[key]));
    if (revisions.get(context) !== rev) return;
    const next = criteria(values);
    context.InventoryDateWarning = next.warning;
    context.InventoryDateWarningVisible = !!next.warning;
    if (!next.terms) return;
    const signature = JSON.stringify(next.terms);
    if (applied.get(context) === signature) return;
    // Initial empty criteria is already defined in the page; avoid an unnecessary reload.
    if (!applied.has(context) && !Object.keys(next.terms).length) {
      applied.set(context, signature);
      return;
    }
    try {
      const filter = nativeCriteria(next.terms);
      if (revisions.get(context) !== rev) return;
      context.InventoryCriteria = filter;
      applied.set(context, signature);
    } catch (error) {
      console.error("[VM Inventory V4] Native filter creation failed", error);
      context.InventoryDateWarning = "Unable to apply filters. See browser console for details.";
      context.InventoryDateWarningVisible = true;
    }
  }
  async function selectStatus(context,status) {
    if (!statuses.includes(status)) return;
    for (const key of statuses) {
      context["InventoryColor"+key] = key === status ? "primary" : "outline";
      context["InventoryChip"+key] = key === status ? ["vm-chip","vm-chip-selected"] : ["vm-chip"];
    }
    context.InventoryStatus = status;
    await refreshCriteria(context);
  }
  // Scope every CSS rule to this page. No replacement of native controls or data grid.
  function installStyle() {
    if (typeof document === "undefined" || document.getElementById("usr-vm-inventory-v4-css")) return;
    document.getElementById("usr-vm-inventory-v2-css")?.remove();
    document.getElementById("usr-vm-inventory-v3-css")?.remove();
    const style = document.createElement("style");
    style.id = "usr-vm-inventory-v4-css";
    style.textContent = `
.vm-inventory-root, #InventoryRoot {
  --vm-purple:#5b21b6; --vm-ink:#111827; --vm-muted:#64748b; --vm-border:#e2e5eb;
  background:#f6f7f9 !important; color:var(--vm-ink); min-width:0; box-sizing:border-box;
  gap:20px !important; padding:24px !important;
}
:is(.vm-inventory-root,#InventoryRoot) #InventoryHeading { align-items:center !important; gap:12px !important; }
:is(.vm-inventory-root,#InventoryRoot) #InventoryTitle { font-size:22px !important; font-weight:750 !important; color:#101828 !important; }
:is(.vm-inventory-root,#InventoryRoot) #InventoryTitle :is(span,label) {font-size:22px !important; font-weight:750 !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventorySubtitle, :is(.vm-inventory-root,#InventoryRoot) #InventorySubtitle * {color:#64748b !important; font-size:13px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-new button {background:linear-gradient(110deg,#5b21b6,#7023ee) !important; border:0 !important; color:#fff !important; border-radius:11px !important; min-height:36px; padding:0 15px !important; font-weight:650 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-info {background:#eff6ff !important; border:1px solid #bfdbfe !important; border-radius:10px !important; padding:11px 15px !important; box-sizing:border-box;}
:is(.vm-inventory-root,#InventoryRoot) .vm-info :is(span,label,crt-label) {color:#2563eb !important; font-size:13px !important; line-height:1.5;}
:is(.vm-inventory-root,#InventoryRoot) .vm-metric {border:1px solid var(--metric-border) !important; background:var(--metric-bg) !important; border-radius:15px !important; min-height:78px; box-sizing:border-box; padding:9px 14px !important; justify-content:center !important; gap:2px !important; overflow:hidden;}
:is(.vm-inventory-root,#InventoryRoot) .vm-active {--metric-bg:#eafbf3;--metric-border:#b5e8ca;--metric-fg:#16a34a;}
:is(.vm-inventory-root,#InventoryRoot) .vm-provisioning {--metric-bg:#eef5ff;--metric-border:#c3d9ff;--metric-fg:#2563eb;}
:is(.vm-inventory-root,#InventoryRoot) .vm-suspended,:is(.vm-inventory-root,#InventoryRoot) .vm-terminating {--metric-bg:#fff9e8;--metric-border:#f6dca3;--metric-fg:#d97706;}
:is(.vm-inventory-root,#InventoryRoot) .vm-terminated {--metric-bg:#f2f3f5;--metric-border:#d5dae2;--metric-fg:#6b7280;}
:is(.vm-inventory-root,#InventoryRoot) .vm-contracts {--metric-bg:#f1ebfa;--metric-border:#d9c8ef;--metric-fg:#5b21b6;}
:is(.vm-inventory-root,#InventoryRoot) .vm-metric crt-indicator-widget {background:transparent !important; border:0 !important; box-shadow:none !important; min-height:0 !important; padding:0 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-metric crt-indicator-widget :is([class*="widget-container"],[class*="indicator-container"],[class*="widget-content"]) {background:transparent !important; border:0 !important; box-shadow:none !important; min-height:0 !important; padding:0 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-metric crt-indicator-widget :is([class*="metric-value"],[class*="indicator-value"]) {color:var(--metric-fg) !important; font-size:23px !important; font-weight:750 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-metric crt-label,:is(.vm-inventory-root,#InventoryRoot) .vm-metric crt-label * {color:var(--metric-fg) !important; font-size:11px !important; font-weight:650 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-filter-card,:is(.vm-inventory-root,#InventoryRoot) .vm-results {background:#fff !important; border:1px solid var(--vm-border) !important; border-radius:15px !important; box-shadow:none !important; min-width:0; box-sizing:border-box;}
:is(.vm-inventory-root,#InventoryRoot) .vm-filter-card {padding:17px 18px !important; gap:12px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-field,:is(.vm-inventory-root,#InventoryRoot) .vm-lookup {min-width:0; gap:5px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-filter-card :is(.crt-input-label,.crt-label,crt-label,label) {font-size:12px !important; font-weight:600 !important; color:#344054 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-field :is(.mat-mdc-text-field-wrapper,.mat-form-field-wrapper,.crt-input-container,.crt-input-wrapper,.crt-date-time-picker-input,.crt-input-control) {border-radius:11px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-field :is(input,.mat-mdc-input-element) {font-size:13px !important; min-height:34px;}
:is(.vm-inventory-root,#InventoryRoot) .vm-field :is(.mat-mdc-notched-outline__leading,.mat-mdc-notched-outline__trailing,.mdc-notched-outline__leading,.mdc-notched-outline__trailing) {border-color:#e2e5eb !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-lookup crt-quick-filter {border:1px solid #e2e5eb !important; border-radius:11px !important; min-height:36px; background:#fff !important; box-sizing:border-box;}
:is(.vm-inventory-root,#InventoryRoot) .vm-lookup crt-quick-filter button {min-height:34px; width:100%; justify-content:space-between !important; border:0 !important; background:transparent !important; color:#111827 !important; font-size:13px !important; padding:0 11px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-status-bar {gap:7px !important; align-items:center !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-chip button {border:1px solid #e2e5eb !important; border-radius:999px !important; background:#fff !important; color:#344054 !important; font-size:11px !important; font-weight:650 !important; min-height:24px !important; height:24px !important; padding:0 12px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-chip-selected button {background:#5b21b6 !important; border-color:#5b21b6 !important; color:#fff !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryDateWarningLabel {color:#b45309 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-results {padding:0 !important; gap:0 !important; overflow:hidden;}
:is(.vm-inventory-root,#InventoryRoot) .vm-match {padding:10px 18px !important; border-bottom:1px solid #edf0f4 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-match crt-indicator-widget,:is(.vm-inventory-root,#InventoryRoot) .vm-match crt-indicator-widget :is([class*="widget-container"],[class*="indicator-container"]) {border:0 !important; box-shadow:none !important; background:transparent !important; min-height:0 !important; padding:0 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-match crt-indicator-widget :is([class*="metric-value"],[class*="indicator-value"]) {font-size:13px !important; font-weight:700 !important; color:#101828 !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryGrid {min-width:0; width:100%;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryGrid .crt-data-table-container {overflow-x:auto !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryGrid :is(.crt-header-cell-caption,.crt-data-table-header-cell-container) {font-size:11px !important; font-weight:650 !important; color:#64748b !important; background:#fff !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryGrid :is(.crt-data-table-cell,.crt-data-table-cell-container) {font-size:12px !important; border-color:#f1f3f6 !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryGrid a {color:#5b21b6 !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryGrid :is(.crt-data-table-row,[role="row"]):hover {background:#f8fafc !important;}
@media(max-width:1100px) { :is(.vm-inventory-root,#InventoryRoot) {padding:16px !important;} :is(.vm-inventory-root,#InventoryRoot) .vm-metric {padding:8px !important;} }
/* V3: compact native text/calendar fields; no input replacement or global CSS. */
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field {gap:4px !important; align-self:start !important; min-height:0 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field :is(crt-input,crt-date-time-picker,crt-datetime-picker,crt-date-picker,.vm-compact-control) {display:block; width:100%; min-width:0; min-height:0 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field :is(.crt-input-label,.input-label,.label-container,.crt-label-container) {margin:0 0 5px !important; padding:0 !important; min-height:0 !important; line-height:16px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field :is(.crt-input-container,.crt-input-wrapper,.crt-input-control,.crt-date-time-picker-input,.input-container,.input-wrapper,.input-field,.mat-mdc-text-field-wrapper,.mat-form-field-wrapper,.mat-form-field-flex,.mdc-text-field,.mat-mdc-form-field-flex) {box-sizing:border-box; border-radius:11px !important; min-height:0 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field :is(.mat-mdc-text-field-wrapper,.mdc-text-field,.crt-input-control,.crt-date-time-picker-input,.input-container,.input-wrapper,.input-field):has(input:not([type=hidden])) {height:36px !important; min-height:36px !important; max-height:36px !important; padding-block:0 !important; border-color:#e2e5eb !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field :is(.mat-mdc-form-field-infix,.mat-form-field-infix) {min-height:0 !important; padding-block:0 !important; display:flex; align-items:center;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field input:not([type=hidden]) {box-sizing:border-box !important; height:34px !important; min-height:0 !important; max-height:36px !important; padding-block:0 !important; border-radius:10px !important; font-size:13px !important; line-height:20px !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field input::placeholder {color:#98a2b3 !important; opacity:1;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field :is(.mat-mdc-form-field-subscript-wrapper,.mat-form-field-subscript-wrapper):not(:has(mat-error)) {height:0 !important; min-height:0 !important; margin:0 !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-date-field :is(button,.mat-datepicker-toggle) {min-height:28px; max-height:36px; align-self:center;}
:is(.vm-inventory-root,#InventoryRoot) .vm-compact-field :is(.crt-input-control,.input-container,.input-wrapper):focus-within {border-color:#a78bfa !important;}
:is(.vm-inventory-root,#InventoryRoot) #InventoryFilterGrid {row-gap:10px !important; column-gap:10px !important; align-items:start !important;}
:is(.vm-inventory-root,#InventoryRoot) .vm-date-warning {color:#b45309 !important; font-size:12px !important;}

`;
    document.head.appendChild(style);
  }
  return {filterAttributes, criteria, nativeCriteria, refreshCriteria, scheduleCriteria, selectStatus};
});

