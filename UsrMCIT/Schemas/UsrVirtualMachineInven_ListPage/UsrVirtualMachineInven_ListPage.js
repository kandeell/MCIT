// VM Inventory V4 — native Freedom UI, based on supplied page.
// Parent: ListPageV3Template. Entity: UsrVirtualMachine.
define("UsrVirtualMachineInven_ListPage", /**SCHEMA_DEPS*/["UsrVMInventoryNativeRuntime"]/**SCHEMA_DEPS*/, function/**SCHEMA_ARGS*/(runtime)/**SCHEMA_ARGS*/ {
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
    "name": "InventoryRoot",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "medium",
      "fitContent": true,
      "color": "primary",
      "padding": {
        "top": "large",
        "left": "large",
        "bottom": "large",
        "right": "large"
      },
      "classes": [
        "vm-inventory-root"
      ]
    },
    "parentName": "Main",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryHeading",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "row",
      "items": [],
      "gap": "small",
      "fitContent": true,
      "justifyContent": "space-between",
      "alignItems": "center"
    },
    "parentName": "InventoryRoot",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryHeadingText",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true
    },
    "parentName": "InventoryHeading",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryTitle",
    "values": {
      "type": "crt.Label",
      "caption": "VM Inventory",
      "labelType": "headline-2",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryHeadingText",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySubtitle",
    "values": {
      "type": "crt.Label",
      "caption": "All provisioned virtual machines across contracts",
      "labelType": "body-large",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryHeadingText",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryNewRequestFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-new"
      ]
    },
    "parentName": "InventoryHeading",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryNewRequest",
    "values": {
      "type": "crt.Button",
      "caption": "New Provisioning Request",
      "color": "primary",
      "size": "medium",
      "iconPosition": "left-icon",
      "clicked": {
        "request": "crt.OpenPageRequest",
        "params": {
          "schemaName": "UsrMCITNewRequest_WizardPage",
          "modelInitConfigs": [
            {
              "action": "add"
            }
          ]
        }
      },
      "icon": "add-button-icon"
    },
    "parentName": "InventoryNewRequestFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryInfoFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-info"
      ]
    },
    "parentName": "InventoryRoot",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryInfo",
    "values": {
      "type": "crt.Label",
      "caption": "ⓘ   VM lifecycle status is tracked independently from request status. A request may be completed while a VM is still provisioning or suspended.",
      "labelType": "body-large",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryInfoFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetrics",
    "values": {
      "type": "crt.GridContainer",
      "columns": [
        "minmax(0, 1fr)",
        "minmax(0, 1fr)",
        "minmax(0, 1fr)",
        "minmax(0, 1fr)",
        "minmax(0, 1fr)",
        "minmax(0, 1fr)"
      ],
      "rows": "minmax(max-content, 32px)",
      "gap": {
        "columnGap": "medium",
        "rowGap": "medium"
      },
      "items": [],
      "fitContent": true
    },
    "parentName": "InventoryRoot",
    "propertyName": "items",
    "index": 2
  },
  {
    "operation": "insert",
    "name": "InventoryMetricActiveFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-metric",
        "vm-active"
      ],
      "layoutConfig": {
        "column": 1,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryMetrics",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetricActive",
    "values": {
      "type": "crt.IndicatorWidget",
      "config": {
        "title": "",
        "theme": "without-fill",
        "layout": {
          "color": "green"
        },
        "text": {
          "template": "{0}",
          "metricMacros": "{0}",
          "labelPosition": "above-under",
          "fontSizeMode": "medium"
        },
        "data": {
          "providing": {
            "attribute": "InventoryMetricActive_Data",
            "schemaName": "UsrVirtualMachine",
            "filters": {
              "filter": {
                "items": {
                  "status0": {
                    "filterType": 1,
                    "comparisonType": 3,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrStatus.Name"
                    },
                    "rightExpression": {
                      "expressionType": 2,
                      "parameter": {
                        "dataValueType": 1,
                        "value": "Active"
                      }
                    },
                    "dataValueType": 1
                  }
                },
                "logicalOperation": 1,
                "isEnabled": true,
                "filterType": 6,
                "rootSchemaName": "UsrVirtualMachine"
              },
              "filterAttributes": []
            },
            "aggregation": {
              "column": {
                "orderDirection": 0,
                "orderPosition": -1,
                "isVisible": true,
                "expression": {
                  "expressionType": 1,
                  "functionArgument": {
                    "expressionType": 0,
                    "columnPath": "Id"
                  },
                  "functionType": 2,
                  "aggregationType": 1,
                  "aggregationEvalType": 1
                }
              }
            },
            "dependencies": []
          },
          "formatting": {
            "type": "number",
            "decimalSeparator": ".",
            "thousandSeparator": ",",
            "decimalPrecision": 0
          },
          "comparisonProviding": null
        },
        "comparison": null
      }
    },
    "parentName": "InventoryMetricActiveFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetricActiveCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Active",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryMetricActiveFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryMetricProvisioningFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-metric",
        "vm-provisioning"
      ],
      "layoutConfig": {
        "column": 2,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryMetrics",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryMetricProvisioning",
    "values": {
      "type": "crt.IndicatorWidget",
      "config": {
        "title": "",
        "theme": "without-fill",
        "layout": {
          "color": "blue"
        },
        "text": {
          "template": "{0}",
          "metricMacros": "{0}",
          "labelPosition": "above-under",
          "fontSizeMode": "medium"
        },
        "data": {
          "providing": {
            "attribute": "InventoryMetricProvisioning_Data",
            "schemaName": "UsrVirtualMachine",
            "filters": {
              "filter": {
                "items": {
                  "status0": {
                    "filterType": 1,
                    "comparisonType": 3,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrStatus.Name"
                    },
                    "rightExpression": {
                      "expressionType": 2,
                      "parameter": {
                        "dataValueType": 1,
                        "value": "Provisioning"
                      }
                    },
                    "dataValueType": 1
                  },
                  "status1": {
                    "filterType": 1,
                    "comparisonType": 3,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrStatus.Name"
                    },
                    "rightExpression": {
                      "expressionType": 2,
                      "parameter": {
                        "dataValueType": 1,
                        "value": "Pending Provisioning"
                      }
                    },
                    "dataValueType": 1
                  }
                },
                "logicalOperation": 1,
                "isEnabled": true,
                "filterType": 6,
                "rootSchemaName": "UsrVirtualMachine"
              },
              "filterAttributes": []
            },
            "aggregation": {
              "column": {
                "orderDirection": 0,
                "orderPosition": -1,
                "isVisible": true,
                "expression": {
                  "expressionType": 1,
                  "functionArgument": {
                    "expressionType": 0,
                    "columnPath": "Id"
                  },
                  "functionType": 2,
                  "aggregationType": 1,
                  "aggregationEvalType": 1
                }
              }
            },
            "dependencies": []
          },
          "formatting": {
            "type": "number",
            "decimalSeparator": ".",
            "thousandSeparator": ",",
            "decimalPrecision": 0
          },
          "comparisonProviding": null
        },
        "comparison": null
      }
    },
    "parentName": "InventoryMetricProvisioningFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetricProvisioningCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Provisioning",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryMetricProvisioningFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryMetricSuspendedFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-metric",
        "vm-suspended"
      ],
      "layoutConfig": {
        "column": 3,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryMetrics",
    "propertyName": "items",
    "index": 2
  },
  {
    "operation": "insert",
    "name": "InventoryMetricSuspended",
    "values": {
      "type": "crt.IndicatorWidget",
      "config": {
        "title": "",
        "theme": "without-fill",
        "layout": {
          "color": "orange"
        },
        "text": {
          "template": "{0}",
          "metricMacros": "{0}",
          "labelPosition": "above-under",
          "fontSizeMode": "medium"
        },
        "data": {
          "providing": {
            "attribute": "InventoryMetricSuspended_Data",
            "schemaName": "UsrVirtualMachine",
            "filters": {
              "filter": {
                "items": {
                  "status0": {
                    "filterType": 1,
                    "comparisonType": 3,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrStatus.Name"
                    },
                    "rightExpression": {
                      "expressionType": 2,
                      "parameter": {
                        "dataValueType": 1,
                        "value": "Suspended"
                      }
                    },
                    "dataValueType": 1
                  }
                },
                "logicalOperation": 1,
                "isEnabled": true,
                "filterType": 6,
                "rootSchemaName": "UsrVirtualMachine"
              },
              "filterAttributes": []
            },
            "aggregation": {
              "column": {
                "orderDirection": 0,
                "orderPosition": -1,
                "isVisible": true,
                "expression": {
                  "expressionType": 1,
                  "functionArgument": {
                    "expressionType": 0,
                    "columnPath": "Id"
                  },
                  "functionType": 2,
                  "aggregationType": 1,
                  "aggregationEvalType": 1
                }
              }
            },
            "dependencies": []
          },
          "formatting": {
            "type": "number",
            "decimalSeparator": ".",
            "thousandSeparator": ",",
            "decimalPrecision": 0
          },
          "comparisonProviding": null
        },
        "comparison": null
      }
    },
    "parentName": "InventoryMetricSuspendedFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetricSuspendedCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Suspended",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryMetricSuspendedFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryMetricTerminatingFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-metric",
        "vm-terminating"
      ],
      "layoutConfig": {
        "column": 4,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryMetrics",
    "propertyName": "items",
    "index": 3
  },
  {
    "operation": "insert",
    "name": "InventoryMetricTerminating",
    "values": {
      "type": "crt.IndicatorWidget",
      "config": {
        "title": "",
        "theme": "without-fill",
        "layout": {
          "color": "orange"
        },
        "text": {
          "template": "{0}",
          "metricMacros": "{0}",
          "labelPosition": "above-under",
          "fontSizeMode": "medium"
        },
        "data": {
          "providing": {
            "attribute": "InventoryMetricTerminating_Data",
            "schemaName": "UsrVirtualMachine",
            "filters": {
              "filter": {
                "items": {
                  "status0": {
                    "filterType": 1,
                    "comparisonType": 3,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrStatus.Name"
                    },
                    "rightExpression": {
                      "expressionType": 2,
                      "parameter": {
                        "dataValueType": 1,
                        "value": "Termination in Progress"
                      }
                    },
                    "dataValueType": 1
                  },
                  "status1": {
                    "filterType": 1,
                    "comparisonType": 3,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrStatus.Name"
                    },
                    "rightExpression": {
                      "expressionType": 2,
                      "parameter": {
                        "dataValueType": 1,
                        "value": "Term in Progress"
                      }
                    },
                    "dataValueType": 1
                  }
                },
                "logicalOperation": 1,
                "isEnabled": true,
                "filterType": 6,
                "rootSchemaName": "UsrVirtualMachine"
              },
              "filterAttributes": []
            },
            "aggregation": {
              "column": {
                "orderDirection": 0,
                "orderPosition": -1,
                "isVisible": true,
                "expression": {
                  "expressionType": 1,
                  "functionArgument": {
                    "expressionType": 0,
                    "columnPath": "Id"
                  },
                  "functionType": 2,
                  "aggregationType": 1,
                  "aggregationEvalType": 1
                }
              }
            },
            "dependencies": []
          },
          "formatting": {
            "type": "number",
            "decimalSeparator": ".",
            "thousandSeparator": ",",
            "decimalPrecision": 0
          },
          "comparisonProviding": null
        },
        "comparison": null
      }
    },
    "parentName": "InventoryMetricTerminatingFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetricTerminatingCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Term in Progress",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryMetricTerminatingFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryMetricTerminatedFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-metric",
        "vm-terminated"
      ],
      "layoutConfig": {
        "column": 5,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryMetrics",
    "propertyName": "items",
    "index": 4
  },
  {
    "operation": "insert",
    "name": "InventoryMetricTerminated",
    "values": {
      "type": "crt.IndicatorWidget",
      "config": {
        "title": "",
        "theme": "without-fill",
        "layout": {
          "color": "gray"
        },
        "text": {
          "template": "{0}",
          "metricMacros": "{0}",
          "labelPosition": "above-under",
          "fontSizeMode": "medium"
        },
        "data": {
          "providing": {
            "attribute": "InventoryMetricTerminated_Data",
            "schemaName": "UsrVirtualMachine",
            "filters": {
              "filter": {
                "items": {
                  "status0": {
                    "filterType": 1,
                    "comparisonType": 3,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrStatus.Name"
                    },
                    "rightExpression": {
                      "expressionType": 2,
                      "parameter": {
                        "dataValueType": 1,
                        "value": "Terminated"
                      }
                    },
                    "dataValueType": 1
                  }
                },
                "logicalOperation": 1,
                "isEnabled": true,
                "filterType": 6,
                "rootSchemaName": "UsrVirtualMachine"
              },
              "filterAttributes": []
            },
            "aggregation": {
              "column": {
                "orderDirection": 0,
                "orderPosition": -1,
                "isVisible": true,
                "expression": {
                  "expressionType": 1,
                  "functionArgument": {
                    "expressionType": 0,
                    "columnPath": "Id"
                  },
                  "functionType": 2,
                  "aggregationType": 1,
                  "aggregationEvalType": 1
                }
              }
            },
            "dependencies": []
          },
          "formatting": {
            "type": "number",
            "decimalSeparator": ".",
            "thousandSeparator": ",",
            "decimalPrecision": 0
          },
          "comparisonProviding": null
        },
        "comparison": null
      }
    },
    "parentName": "InventoryMetricTerminatedFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetricTerminatedCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Terminated",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryMetricTerminatedFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryMetricContractsFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-metric",
        "vm-contracts"
      ],
      "layoutConfig": {
        "column": 6,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryMetrics",
    "propertyName": "items",
    "index": 5
  },
  {
    "operation": "insert",
    "name": "InventoryMetricContracts",
    "values": {
      "type": "crt.IndicatorWidget",
      "config": {
        "title": "",
        "theme": "without-fill",
        "layout": {
          "color": "purple"
        },
        "text": {
          "template": "{0}",
          "metricMacros": "{0}",
          "labelPosition": "above-under",
          "fontSizeMode": "medium"
        },
        "data": {
          "providing": {
            "attribute": "InventoryMetricContracts_Data",
            "schemaName": "UsrVirtualMachine",
            "filters": {
              "filter": {
                "items": {
                  "hasContract": {
                    "filterType": 2,
                    "comparisonType": 2,
                    "isNull": false,
                    "isEnabled": true,
                    "leftExpression": {
                      "expressionType": 0,
                      "columnPath": "UsrContract"
                    },
                    "dataValueType": 10
                  }
                },
                "logicalOperation": 0,
                "isEnabled": true,
                "filterType": 6,
                "rootSchemaName": "UsrVirtualMachine"
              },
              "filterAttributes": []
            },
            "aggregation": {
              "column": {
                "orderDirection": 0,
                "orderPosition": -1,
                "isVisible": true,
                "expression": {
                  "expressionType": 1,
                  "functionArgument": {
                    "expressionType": 0,
                    "columnPath": "UsrContract"
                  },
                  "functionType": 2,
                  "aggregationType": 1,
                  "aggregationEvalType": 2
                }
              }
            },
            "dependencies": []
          },
          "formatting": {
            "type": "number",
            "decimalSeparator": ".",
            "thousandSeparator": ",",
            "decimalPrecision": 0
          },
          "comparisonProviding": null
        },
        "comparison": null
      }
    },
    "parentName": "InventoryMetricContractsFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMetricContractsCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Contracts w/ VMs",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryMetricContractsFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryFilterCard",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "small",
      "fitContent": true,
      "padding": {
        "top": "medium",
        "right": "medium",
        "bottom": "medium",
        "left": "medium"
      },
      "classes": [
        "vm-filter-card"
      ]
    },
    "parentName": "InventoryRoot",
    "propertyName": "items",
    "index": 3
  },
  {
    "operation": "insert",
    "name": "InventoryFilterGrid",
    "values": {
      "type": "crt.GridContainer",
      "columns": [
        "minmax(0, 1fr)",
        "minmax(0, 1fr)",
        "minmax(0, 1fr)",
        "minmax(0, 1fr)"
      ],
      "rows": "minmax(max-content, 32px)",
      "gap": {
        "columnGap": "small",
        "rowGap": "small"
      },
      "items": [],
      "fitContent": true
    },
    "parentName": "InventoryFilterCard",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySearchControlFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-field",
        "vm-compact-field",
        "vm-text-field"
      ],
      "layoutConfig": {
        "column": 1,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryFilterGrid",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySearchControl",
    "values": {
      "type": "crt.Input",
      "label": "Search VM",
      "labelPosition": "above",
      "appearance": "outline",
      "control": "$InventorySearch",
      "placeholder": "VM ID or name…",
      "classes": [
        "vm-compact-control"
      ]
    },
    "parentName": "InventorySearchControlFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryContractFilterControlFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-lookup"
      ],
      "layoutConfig": {
        "column": 2,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryFilterGrid",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryContractFilterControlCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Contract",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryContractFilterControlFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryContractFilterControl",
    "values": {
      "type": "crt.QuickFilter",
      "config": {
        "caption": "All contracts",
        "icon": "filter-column-icon",
        "iconPosition": "right-icon",
        "entitySchemaName": "UsrMCITContract",
        "defaultValue": []
      },
      "filterType": "lookup",
      "_filterOptions": {
        "expose": [
          {
            "attribute": "InventoryContractFilter",
            "converters": [
              {
                "converter": "crt.QuickFilterAttributeConverter",
                "args": [
                  {
                    "target": {
                      "viewAttributeName": "InventoryRows",
                      "filterColumn": "UsrContract"
                    },
                    "quickFilterType": "lookup"
                  }
                ]
              }
            ]
          }
        ],
        "from": "InventoryContractFilterValue"
      }
    },
    "parentName": "InventoryContractFilterControlFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryAuthorityFilterControlFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-lookup"
      ],
      "layoutConfig": {
        "column": 3,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryFilterGrid",
    "propertyName": "items",
    "index": 2
  },
  {
    "operation": "insert",
    "name": "InventoryAuthorityFilterControlCaption",
    "values": {
      "type": "crt.Label",
      "caption": "Authority",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryAuthorityFilterControlFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryAuthorityFilterControl",
    "values": {
      "type": "crt.QuickFilter",
      "config": {
        "caption": "All authorities",
        "icon": "filter-column-icon",
        "iconPosition": "right-icon",
        "entitySchemaName": "Account",
        "defaultValue": []
      },
      "filterType": "lookup",
      "_filterOptions": {
        "expose": [
          {
            "attribute": "InventoryAuthorityFilter",
            "converters": [
              {
                "converter": "crt.QuickFilterAttributeConverter",
                "args": [
                  {
                    "target": {
                      "viewAttributeName": "InventoryRows",
                      "filterColumn": "UsrAccount"
                    },
                    "quickFilterType": "lookup"
                  }
                ]
              }
            ]
          }
        ],
        "from": "InventoryAuthorityFilterValue"
      }
    },
    "parentName": "InventoryAuthorityFilterControlFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryEnvironmentControlFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-field",
        "vm-compact-field",
        "vm-text-field"
      ],
      "layoutConfig": {
        "column": 4,
        "row": 1,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryFilterGrid",
    "propertyName": "items",
    "index": 3
  },
  {
    "operation": "insert",
    "name": "InventoryEnvironmentControl",
    "values": {
      "type": "crt.Input",
      "label": "Environment",
      "labelPosition": "above",
      "appearance": "outline",
      "control": "$InventoryEnvironment",
      "placeholder": "All environments",
      "classes": [
        "vm-compact-control"
      ]
    },
    "parentName": "InventoryEnvironmentControlFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryOSFilterControlFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-lookup"
      ],
      "layoutConfig": {
        "column": 1,
        "row": 2,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryFilterGrid",
    "propertyName": "items",
    "index": 4
  },
  {
    "operation": "insert",
    "name": "InventoryOSFilterControlCaption",
    "values": {
      "type": "crt.Label",
      "caption": "OS",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryOSFilterControlFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryOSFilterControl",
    "values": {
      "type": "crt.QuickFilter",
      "config": {
        "caption": "All OS",
        "icon": "filter-column-icon",
        "iconPosition": "right-icon",
        "entitySchemaName": "UsrMCITOperatingSystem",
        "defaultValue": []
      },
      "filterType": "lookup",
      "_filterOptions": {
        "expose": [
          {
            "attribute": "InventoryOSFilter",
            "converters": [
              {
                "converter": "crt.QuickFilterAttributeConverter",
                "args": [
                  {
                    "target": {
                      "viewAttributeName": "InventoryRows",
                      "filterColumn": "UsrOperatingSystem"
                    },
                    "quickFilterType": "lookup"
                  }
                ]
              }
            ]
          }
        ],
        "from": "InventoryOSFilterValue"
      }
    },
    "parentName": "InventoryOSFilterControlFrame",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryDateFromControlFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-field",
        "vm-compact-field",
        "vm-date-field"
      ],
      "layoutConfig": {
        "column": 2,
        "row": 2,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryFilterGrid",
    "propertyName": "items",
    "index": 5
  },
  {
    "operation": "insert",
    "name": "InventoryDateFromControl",
    "values": {
      "type": "crt.DateTimePicker",
      "label": "Provisioned From",
      "labelPosition": "above",
      "appearance": "outline",
      "control": "$InventoryDateFrom",
      "pickerType": "date",
      "classes": [
        "vm-compact-control"
      ],
      "placeholder": "mm/dd/yyyy"
    },
    "parentName": "InventoryDateFromControlFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryDateToControlFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-field",
        "vm-compact-field",
        "vm-date-field"
      ],
      "layoutConfig": {
        "column": 3,
        "row": 2,
        "colSpan": 1,
        "rowSpan": 1
      }
    },
    "parentName": "InventoryFilterGrid",
    "propertyName": "items",
    "index": 6
  },
  {
    "operation": "insert",
    "name": "InventoryDateToControl",
    "values": {
      "type": "crt.DateTimePicker",
      "label": "Provisioned To",
      "labelPosition": "above",
      "appearance": "outline",
      "control": "$InventoryDateTo",
      "pickerType": "date",
      "classes": [
        "vm-compact-control"
      ],
      "placeholder": "mm/dd/yyyy"
    },
    "parentName": "InventoryDateToControlFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryDateWarningLabel",
    "values": {
      "type": "crt.Label",
      "caption": "$InventoryDateWarning",
      "visible": "$InventoryDateWarningVisible",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label",
      "classes": [
        "vm-date-warning"
      ]
    },
    "parentName": "InventoryFilterCard",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventoryStatusBar",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "row",
      "items": [],
      "gap": "small",
      "fitContent": true,
      "alignItems": "center",
      "wrap": "wrap",
      "classes": [
        "vm-status-bar"
      ]
    },
    "parentName": "InventoryFilterCard",
    "propertyName": "items",
    "index": 2
  },
  {
    "operation": "insert",
    "name": "InventoryStatusLabel",
    "values": {
      "type": "crt.Label",
      "caption": "Status:",
      "labelType": "body-small",
      "labelTextAlign": "start",
      "headingLevel": "label"
    },
    "parentName": "InventoryStatusBar",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySelectAllFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": "$InventoryChipAll"
    },
    "parentName": "InventoryStatusBar",
    "propertyName": "items",
    "index": 1
  },
  {
    "operation": "insert",
    "name": "InventorySelectAll",
    "values": {
      "type": "crt.Button",
      "caption": "All",
      "color": "$InventoryColorAll",
      "size": "small",
      "iconPosition": "only-text",
      "clicked": {
        "request": "usr.FilterInventoryStatus",
        "params": {
          "status": "All"
        }
      }
    },
    "parentName": "InventorySelectAllFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySelectActiveFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": "$InventoryChipActive"
    },
    "parentName": "InventoryStatusBar",
    "propertyName": "items",
    "index": 2
  },
  {
    "operation": "insert",
    "name": "InventorySelectActive",
    "values": {
      "type": "crt.Button",
      "caption": "Active",
      "color": "$InventoryColorActive",
      "size": "small",
      "iconPosition": "only-text",
      "clicked": {
        "request": "usr.FilterInventoryStatus",
        "params": {
          "status": "Active"
        }
      }
    },
    "parentName": "InventorySelectActiveFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySelectProvisioningFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": "$InventoryChipProvisioning"
    },
    "parentName": "InventoryStatusBar",
    "propertyName": "items",
    "index": 3
  },
  {
    "operation": "insert",
    "name": "InventorySelectProvisioning",
    "values": {
      "type": "crt.Button",
      "caption": "Provisioning",
      "color": "$InventoryColorProvisioning",
      "size": "small",
      "iconPosition": "only-text",
      "clicked": {
        "request": "usr.FilterInventoryStatus",
        "params": {
          "status": "Provisioning"
        }
      }
    },
    "parentName": "InventorySelectProvisioningFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySelectSuspendedFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": "$InventoryChipSuspended"
    },
    "parentName": "InventoryStatusBar",
    "propertyName": "items",
    "index": 4
  },
  {
    "operation": "insert",
    "name": "InventorySelectSuspended",
    "values": {
      "type": "crt.Button",
      "caption": "Suspended",
      "color": "$InventoryColorSuspended",
      "size": "small",
      "iconPosition": "only-text",
      "clicked": {
        "request": "usr.FilterInventoryStatus",
        "params": {
          "status": "Suspended"
        }
      }
    },
    "parentName": "InventorySelectSuspendedFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySelectTerminatingFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": "$InventoryChipTerminating"
    },
    "parentName": "InventoryStatusBar",
    "propertyName": "items",
    "index": 5
  },
  {
    "operation": "insert",
    "name": "InventorySelectTerminating",
    "values": {
      "type": "crt.Button",
      "caption": "Term in Progress",
      "color": "$InventoryColorTerminating",
      "size": "small",
      "iconPosition": "only-text",
      "clicked": {
        "request": "usr.FilterInventoryStatus",
        "params": {
          "status": "Terminating"
        }
      }
    },
    "parentName": "InventorySelectTerminatingFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventorySelectTerminatedFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": "$InventoryChipTerminated"
    },
    "parentName": "InventoryStatusBar",
    "propertyName": "items",
    "index": 6
  },
  {
    "operation": "insert",
    "name": "InventorySelectTerminated",
    "values": {
      "type": "crt.Button",
      "caption": "Terminated",
      "color": "$InventoryColorTerminated",
      "size": "small",
      "iconPosition": "only-text",
      "clicked": {
        "request": "usr.FilterInventoryStatus",
        "params": {
          "status": "Terminated"
        }
      }
    },
    "parentName": "InventorySelectTerminatedFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryResults",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-results"
      ]
    },
    "parentName": "InventoryRoot",
    "propertyName": "items",
    "index": 4
  },
  {
    "operation": "insert",
    "name": "InventoryMatchCountFrame",
    "values": {
      "type": "crt.FlexContainer",
      "direction": "column",
      "items": [],
      "gap": "none",
      "fitContent": true,
      "classes": [
        "vm-match"
      ]
    },
    "parentName": "InventoryResults",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryMatchCount",
    "values": {
      "type": "crt.IndicatorWidget",
      "config": {
        "title": "",
        "theme": "without-fill",
        "layout": {
          "color": "dark-blue"
        },
        "text": {
          "template": "{0} VMs",
          "metricMacros": "{0}",
          "labelPosition": "above-under",
          "fontSizeMode": "small"
        },
        "data": {
          "providing": {
            "attribute": "InventoryMatchCount_Data",
            "schemaName": "UsrVirtualMachine",
            "filters": {
              "filter": {
                "items": {},
                "logicalOperation": 0,
                "isEnabled": true,
                "filterType": 6,
                "rootSchemaName": "UsrVirtualMachine"
              },
              "filterAttributes": [
                {
                  "attribute": "InventoryCriteria",
                  "loadOnChange": true
                },
                {
                  "attribute": "InventoryContractFilter",
                  "loadOnChange": true
                },
                {
                  "attribute": "InventoryAuthorityFilter",
                  "loadOnChange": true
                },
                {
                  "attribute": "InventoryOSFilter",
                  "loadOnChange": true
                }
              ]
            },
            "aggregation": {
              "column": {
                "orderDirection": 0,
                "orderPosition": -1,
                "isVisible": true,
                "expression": {
                  "expressionType": 1,
                  "functionArgument": {
                    "expressionType": 0,
                    "columnPath": "Id"
                  },
                  "functionType": 2,
                  "aggregationType": 1,
                  "aggregationEvalType": 1
                }
              }
            },
            "dependencies": []
          },
          "formatting": {
            "type": "number",
            "decimalSeparator": ".",
            "thousandSeparator": ",",
            "decimalPrecision": 0
          },
          "comparisonProviding": null
        },
        "comparison": null
      }
    },
    "parentName": "InventoryMatchCountFrame",
    "propertyName": "items",
    "index": 0
  },
  {
    "operation": "insert",
    "name": "InventoryGrid",
    "values": {
      "type": "crt.DataGrid",
      "items": "$InventoryRows",
      "primaryColumnName": "InventoryDS_Id",
      "sorting": "$InventorySorting | crt.ToDataTableSortingConfig: 'InventoryRows'",
      "fitContent": true,
      "features": {
        "editable": {
          "enable": false,
          "itemsCreation": false
        },
        "rows": {
          "selection": {
            "enable": false
          }
        },
        "columns": {
          "adding": false
        }
      },
      "columns": [
        {
          "id": "f892c146-fb15-4f6f-a0fc-5afcc2d3dd1f",
          "code": "InventoryDS_UsrVMCode",
          "path": "UsrVMCode",
          "caption": "VM ID",
          "dataValueType": 1
        },
        {
          "id": "eec838af-2c54-4070-b4b2-f3e9225edf9e",
          "code": "InventoryDS_UsrName",
          "path": "UsrName",
          "caption": "VM Name",
          "dataValueType": 1
        },
        {
          "id": "d1963e19-0478-43ab-bc19-00e4a008806c",
          "code": "InventoryDS_UsrSourceRequestItem_UsrRequest_UsrNumber",
          "path": "UsrSourceRequestItem.UsrRequest.UsrNumber",
          "caption": "Request ID",
          "dataValueType": 1
        },
        {
          "id": "d7e2d6ca-fa28-446f-bfeb-ad3107f370d3",
          "code": "InventoryDS_UsrContract",
          "path": "UsrContract",
          "caption": "Contract",
          "dataValueType": 10
        },
        {
          "id": "2e80216c-17a1-4d71-a096-51b6a8880f0a",
          "code": "InventoryDS_UsrAccount",
          "path": "UsrAccount",
          "caption": "Authority",
          "dataValueType": 10
        },
        {
          "id": "ceaf089f-b614-4de9-9496-464892f43e5e",
          "code": "InventoryDS_UsrProject",
          "path": "UsrProject",
          "caption": "Project ID",
          "dataValueType": 10
        },
        {
          "id": "4f718a9b-cd81-4bfd-b94e-4cb95cc21e0f",
          "code": "InventoryDS_UsrEnvironment",
          "path": "UsrEnvironment",
          "caption": "Env",
          "dataValueType": 1
        },
        {
          "id": "f3e80d3f-3330-4774-8991-d710a488c1cc",
          "code": "InventoryDS_UsrCPU",
          "path": "UsrCPU",
          "caption": "CPU",
          "dataValueType": 4
        },
        {
          "id": "bc423868-8dd3-4769-8a16-b9e1727e0d5c",
          "code": "InventoryDS_UsrRAMGB",
          "path": "UsrRAMGB",
          "caption": "RAM (GB)",
          "dataValueType": 5
        },
        {
          "id": "b7c24453-1145-44fb-8846-02dcec5c19ef",
          "code": "InventoryDS_UsrStorageGB",
          "path": "UsrStorageGB",
          "caption": "Storage (GB)",
          "dataValueType": 5
        },
        {
          "id": "e576d694-0609-4be9-a83d-9e8b69308848",
          "code": "InventoryDS_UsrStatus",
          "path": "UsrStatus",
          "caption": "Status",
          "dataValueType": 10
        },
        {
          "id": "87568177-47ac-4ff2-a5e2-f9fa4f0d2936",
          "code": "InventoryDS_UsrAllocatedPoints",
          "path": "UsrAllocatedPoints",
          "caption": "Pts",
          "dataValueType": 5
        },
        {
          "id": "19ac951b-bf7e-4a62-bf45-eb5b89ee89af",
          "code": "InventoryDS_UsrProvisionedOn",
          "path": "UsrProvisionedOn",
          "caption": "Provisioned",
          "dataValueType": 7
        }
      ],
      "rowToolbarItems": [
        {
          "type": "crt.MenuItem",
          "caption": "View",
          "icon": "edit-row-action",
          "clicked": {
            "request": "crt.OpenPageRequest",
            "params": {
              "schemaName": "UsrVMInventory_FormPage",
              "modelInitConfigs": [
                {
                  "action": "edit",
                  "recordId": "$InventoryRows.InventoryDS_Id"
                }
              ]
            }
          }
        }
      ]
    },
    "parentName": "InventoryResults",
    "propertyName": "items",
    "index": 1
  }
]/**SCHEMA_VIEW_CONFIG_DIFF*/,
    viewModelConfigDiff: /**SCHEMA_VIEW_MODEL_CONFIG_DIFF*/[
  {
    "operation": "merge",
    "path": [
      "attributes"
    ],
    "values": {
      "InventoryRows": {
        "isCollection": true,
        "modelConfig": {
          "path": "InventoryDS",
          "pagingConfig": {
            "rowCount": 30
          },
          "sortingConfig": {
            "attributeName": "InventorySorting",
            "default": [
              {
                "columnName": "UsrProvisionedOn",
                "direction": "desc"
              }
            ]
          },
          "filterAttributes": [
            {
              "name": "InventoryCriteria",
              "loadOnChange": true
            },
            {
              "name": "InventoryContractFilter",
              "loadOnChange": true
            },
            {
              "name": "InventoryAuthorityFilter",
              "loadOnChange": true
            },
            {
              "name": "InventoryOSFilter",
              "loadOnChange": true
            }
          ]
        },
        "viewModelConfig": {
          "attributes": {
            "InventoryDS_Id": {
              "modelConfig": {
                "path": "InventoryDS.Id"
              }
            },
            "InventoryDS_UsrVMCode": {
              "modelConfig": {
                "path": "InventoryDS.UsrVMCode"
              }
            },
            "InventoryDS_UsrName": {
              "modelConfig": {
                "path": "InventoryDS.UsrName"
              }
            },
            "InventoryDS_UsrSourceRequestItem_UsrRequest_UsrNumber": {
              "modelConfig": {
                "path": "InventoryDS.UsrSourceRequestItem.UsrRequest.UsrNumber"
              }
            },
            "InventoryDS_UsrContract": {
              "modelConfig": {
                "path": "InventoryDS.UsrContract"
              }
            },
            "InventoryDS_UsrAccount": {
              "modelConfig": {
                "path": "InventoryDS.UsrAccount"
              }
            },
            "InventoryDS_UsrProject": {
              "modelConfig": {
                "path": "InventoryDS.UsrProject"
              }
            },
            "InventoryDS_UsrEnvironment": {
              "modelConfig": {
                "path": "InventoryDS.UsrEnvironment"
              }
            },
            "InventoryDS_UsrOperatingSystem": {
              "modelConfig": {
                "path": "InventoryDS.UsrOperatingSystem"
              }
            },
            "InventoryDS_UsrCPU": {
              "modelConfig": {
                "path": "InventoryDS.UsrCPU"
              }
            },
            "InventoryDS_UsrRAMGB": {
              "modelConfig": {
                "path": "InventoryDS.UsrRAMGB"
              }
            },
            "InventoryDS_UsrStorageGB": {
              "modelConfig": {
                "path": "InventoryDS.UsrStorageGB"
              }
            },
            "InventoryDS_UsrStatus": {
              "modelConfig": {
                "path": "InventoryDS.UsrStatus"
              }
            },
            "InventoryDS_UsrAllocatedPoints": {
              "modelConfig": {
                "path": "InventoryDS.UsrAllocatedPoints"
              }
            },
            "InventoryDS_UsrProvisionedOn": {
              "modelConfig": {
                "path": "InventoryDS.UsrProvisionedOn"
              }
            }
          }
        }
      },
      "InventorySorting": {},
      "InventorySearch": {
        "value": ""
      },
      "InventoryEnvironment": {
        "value": ""
      },
      "InventoryDateFrom": {
        "value": null
      },
      "InventoryDateTo": {
        "value": null
      },
      "InventoryStatus": {
        "value": "All"
      },
      "InventoryCriteria": {
        "value": {
          "items": {},
          "logicalOperation": 0,
          "isEnabled": true,
          "filterType": 6,
          "rootSchemaName": "UsrVirtualMachine"
        }
      },
      "InventoryContractFilter": {},
      "InventoryAuthorityFilter": {},
      "InventoryOSFilter": {},
      "InventoryContractFilterValue": {},
      "InventoryAuthorityFilterValue": {},
      "InventoryOSFilterValue": {},
      "InventoryColorAll": {
        "value": "primary"
      },
      "InventoryColorActive": {
        "value": "outline"
      },
      "InventoryColorProvisioning": {
        "value": "outline"
      },
      "InventoryColorSuspended": {
        "value": "outline"
      },
      "InventoryColorTerminating": {
        "value": "outline"
      },
      "InventoryColorTerminated": {
        "value": "outline"
      },
      "InventoryChipAll": {
        "value": [
          "vm-chip",
          "vm-chip-selected"
        ]
      },
      "InventoryChipActive": {
        "value": [
          "vm-chip"
        ]
      },
      "InventoryChipProvisioning": {
        "value": [
          "vm-chip"
        ]
      },
      "InventoryChipSuspended": {
        "value": [
          "vm-chip"
        ]
      },
      "InventoryChipTerminating": {
        "value": [
          "vm-chip"
        ]
      },
      "InventoryChipTerminated": {
        "value": [
          "vm-chip"
        ]
      },
      "InventoryDateWarning": {
        "value": ""
      },
      "InventoryDateWarningVisible": {
        "value": false
      }
    }
  }
]/**SCHEMA_VIEW_MODEL_CONFIG_DIFF*/,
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
      },
      "InventoryDS": {
        "type": "crt.EntityDataSource",
        "scope": "viewElement",
        "config": {
          "entitySchemaName": "UsrVirtualMachine",
          "attributes": {
            "Id": {
              "path": "Id"
            },
            "UsrVMCode": {
              "path": "UsrVMCode"
            },
            "UsrName": {
              "path": "UsrName"
            },
            "UsrSourceRequestItem.UsrRequest.UsrNumber": {
              "path": "UsrSourceRequestItem.UsrRequest.UsrNumber"
            },
            "UsrContract": {
              "path": "UsrContract"
            },
            "UsrAccount": {
              "path": "UsrAccount"
            },
            "UsrProject": {
              "path": "UsrProject"
            },
            "UsrEnvironment": {
              "path": "UsrEnvironment"
            },
            "UsrOperatingSystem": {
              "path": "UsrOperatingSystem"
            },
            "UsrCPU": {
              "path": "UsrCPU"
            },
            "UsrRAMGB": {
              "path": "UsrRAMGB"
            },
            "UsrStorageGB": {
              "path": "UsrStorageGB"
            },
            "UsrStatus": {
              "path": "UsrStatus"
            },
            "UsrAllocatedPoints": {
              "path": "UsrAllocatedPoints"
            },
            "UsrProvisionedOn": {
              "path": "UsrProvisionedOn"
            }
          }
        }
      }
    }
  }
]/**SCHEMA_MODEL_CONFIG_DIFF*/,
    handlers: /**SCHEMA_HANDLERS*/[
      {
        request: "crt.HandleViewModelInitRequest",
        handler: async (request, next) => {
          const result = await next?.handle(request);
          await runtime.refreshCriteria(request.$context);
          return result;
        }
      },
      {
        request: "crt.HandleViewModelAttributeChangeRequest",
        handler: async (request, next) => {
          const result = await next?.handle(request);
          if (runtime.filterAttributes.includes(request.attributeName)) {
            runtime.scheduleCriteria(request.$context);
          }
          return result;
        }
      },
      {
        request: "usr.FilterInventoryStatus",
        handler: async (request, next) => {
          await runtime.selectStatus(request.$context, request.status);
          return next?.handle(request);
        }
      }
    ]/**SCHEMA_HANDLERS*/,
    converters: /**SCHEMA_CONVERTERS*/{}/**SCHEMA_CONVERTERS*/,
    validators: /**SCHEMA_VALIDATORS*/{}/**SCHEMA_VALIDATORS*/
  };
});
