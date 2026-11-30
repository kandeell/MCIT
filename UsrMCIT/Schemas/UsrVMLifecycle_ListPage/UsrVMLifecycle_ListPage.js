// VM Lifecycle — native editable header / notice + service-backed runtime body.
// Existing schema: UsrVMLifecycle_ListPage; parent: ListPageV3Template.
define("UsrVMLifecycle_ListPage", /**SCHEMA_DEPS*/["UsrVMLifecycleNativeRuntime"]/**SCHEMA_DEPS*/, function/**SCHEMA_ARGS*/(runtime)/**SCHEMA_ARGS*/ {
  return {
    viewConfigDiff: /**SCHEMA_VIEW_CONFIG_DIFF*/[
  {
    "operation": "remove",
    "name": "MainHeader"
  },
  {
    "operation": "remove",
    "name": "MainContainer"
  },
  {
    "operation": "insert",
    "name": "LifecycleRoot",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "medium",
      "fitContent": true,
      "classes": [
        "mcit-lc-root"
      ],
      "padding": {
        "top": "large",
        "bottom": "large",
        "left": "large",
        "right": "large"
      }
    },
    "parentName": "Main",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "LifecycleHeading",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "row",
      "items": [],
      "gap": "small",
      "fitContent": true,
      "justifyContent": "space-between",
      "alignItems": "center",
      "classes": [
        "mcit-lc-list-only"
      ]
    },
    "parentName": "LifecycleRoot",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "LifecycleHeadingText",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "small",
      "fitContent": true
    },
    "parentName": "LifecycleHeading",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "LifecycleTitle",
    "values": {
      "type": "crt.Label",
      "caption": "VM Lifecycle Management",
      "labelType": "headline-2",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "LifecycleHeadingText",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "LifecycleSubtitle",
    "values": {
      "type": "crt.Label",
      "caption": "Request upgrades, downgrades, or termination for provisioned VMs",
      "labelType": "body-large",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "LifecycleHeadingText",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "LifecycleHistoryFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "small",
      "fitContent": true,
      "classes": [
        "mcit-lc-history"
      ]
    },
    "parentName": "LifecycleHeading",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "LifecycleHistory",
    "values": {
      "type": "crt.Button",
      "caption": "Request History",
      "color": "outline",
      "size": "medium",
      "iconPosition": "only-text",
      "clicked": {
        "request": "usr.OpenVMLifecycleHistory"
      }
    },
    "parentName": "LifecycleHistoryFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "LifecycleNoticeFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "small",
      "fitContent": true,
      "classes": [
        "mcit-lc-notice",
        "mcit-lc-list-only"
      ]
    },
    "parentName": "LifecycleRoot",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "LifecycleNotice",
    "values": {
      "type": "crt.Label",
      "caption": "ⓘ  Lifecycle requests require TE Operations review and approval. Draft saving is enabled; submission and execution are not connected.",
      "labelType": "body-large",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "LifecycleNoticeFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "LifecycleBody",
    "values": {
      "type": "usr.UsrVMLifecycleBodyV6"
    },
    "parentName": "LifecycleRoot",
    "propertyName": "items",
    "index": 2
  }
]/**SCHEMA_VIEW_CONFIG_DIFF*/,
    viewModelConfigDiff: /**SCHEMA_VIEW_MODEL_CONFIG_DIFF*/[]/**SCHEMA_VIEW_MODEL_CONFIG_DIFF*/,
    modelConfigDiff: /**SCHEMA_MODEL_CONFIG_DIFF*/[
  {
    "operation": "merge",
    "path": [
      "dataSources"
    ],
    "values": {
      "PDS": {
        "type": "crt.EntityDataSource",
        "scope": "page",
        "config": {
          "entitySchemaName": "UsrVirtualMachine"
        }
      }
    }
  }
]/**SCHEMA_MODEL_CONFIG_DIFF*/,
    handlers: /**SCHEMA_HANDLERS*/[
      {request:"crt.HandleViewModelInitRequest",handler:async(request,next)=>{const result=await next?.handle(request);runtime.installStyle();return result;}},
      {request:"usr.OpenVMLifecycleHistory",handler:async(request,next)=>{runtime.openHistory();return next?.handle(request);}}
    ]/**SCHEMA_HANDLERS*/,
    converters: /**SCHEMA_CONVERTERS*/{}/**SCHEMA_CONVERTERS*/,
    validators: /**SCHEMA_VALIDATORS*/{}/**SCHEMA_VALIDATORS*/
  };
});
