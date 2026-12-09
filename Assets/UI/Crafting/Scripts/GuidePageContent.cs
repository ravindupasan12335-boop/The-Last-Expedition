using System;
using UnityEngine;

namespace LastExpedition.UI.Crafting
{
    /// <summary>
    /// One hand-written page of the guidebook. Every page is authored separately in
    /// the Inspector: <see cref="title"/> is the page heading, <see cref="body"/> is
    /// the guide text shown underneath it.
    /// </summary>
    [Serializable]
    public struct GuidePageContent
    {
        [Tooltip("Heading shown at the top of the page.")]
        public string title;

        [TextArea(8, 30)]
        [Tooltip("Guide text shown on the page. Line breaks are preserved.")]
        public string body;

        public GuidePageContent(string title, string body)
        {
            this.title = title;
            this.body = body;
        }

        public bool IsEmpty =>
            string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body);
    }
}
