namespace WinLockscreen.Widget;

/// <summary>
/// Adaptive Card templates. The template is static; all values come from the JSON data
/// built in WidgetProvider.BuildData and are bound with ${...} expressions.
/// Preview/edit them at https://adaptivecards.microsoft.com/designer (host: Windows Widgets).
/// </summary>
internal static class WidgetTemplates
{
    public const string HomelabStatus = """
    {
      "type": "AdaptiveCard",
      "$schema": "http://adaptivecards.io/schemas/adaptive-card.json",
      "version": "1.5",
      "body": [
        {
          "type": "ColumnSet",
          "columns": [
            {
              "type": "Column",
              "width": "stretch",
              "items": [
                { "type": "TextBlock", "text": "${title}", "weight": "Bolder", "size": "Medium" }
              ]
            },
            {
              "type": "Column",
              "width": "auto",
              "verticalContentAlignment": "Center",
              "items": [
                { "type": "TextBlock", "text": "${updated}", "isSubtle": true, "size": "Small" }
              ]
            }
          ]
        },
        {
          "type": "TextBlock",
          "text": "No hosts configured. Edit %USERPROFILE%\\.win-lockscreen\\config.json",
          "wrap": true,
          "isSubtle": true,
          "size": "Small",
          "$when": "${empty}"
        },
        {
          "type": "Container",
          "$data": "${hosts}",
          "separator": true,
          "spacing": "Medium",
          "items": [
            {
              "type": "ColumnSet",
              "columns": [
                {
                  "type": "Column",
                  "width": "stretch",
                  "items": [
                    { "type": "TextBlock", "text": "${name}", "weight": "Bolder" },
                    { "type": "TextBlock", "text": "${subtitle}", "isSubtle": true, "size": "Small", "spacing": "None", "$when": "${showSubtitle}" }
                  ]
                },
                {
                  "type": "Column",
                  "width": "auto",
                  "verticalContentAlignment": "Center",
                  "items": [
                    { "type": "TextBlock", "text": "${statusText}", "color": "${statusColor}", "weight": "Bolder", "size": "Small" }
                  ]
                }
              ]
            },
            { "type": "TextBlock", "text": "${metricsLine}", "size": "Small", "spacing": "Small", "wrap": true, "$when": "${hasMetrics}" },
            { "type": "TextBlock", "text": "${footer}", "size": "Small", "isSubtle": true, "spacing": "None", "wrap": true, "$when": "${showFooter}" }
          ]
        }
      ],
      "actions": [
        { "type": "Action.Execute", "title": "Refresh", "verb": "refresh" }
      ]
    }
    """;
}
