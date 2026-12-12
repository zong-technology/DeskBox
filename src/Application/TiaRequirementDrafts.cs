using System;
using System.Collections.Generic;
using System.IO;
using DeskBox.Core;
using DeskBox.Engineering;

namespace DeskBox.AppServices
{
    /// <summary>Unsubmitted PLC requirements for one desktop session. Only an explicit save writes to disk.</summary>
    public sealed class TiaRequirementDrafts
    {
        private readonly Dictionary<string, string> drafts = new Dictionary<string, string>(StringComparer.Ordinal);

        public string Read(ProjectContext project, bool local)
        {
            string path = DraftPath(project, local);
            lock (drafts)
            {
                string text;
                return drafts.TryGetValue(path, out text) ? text : Json.Load(path, "");
            }
        }

        public void Remember(ProjectContext project, bool local, string text)
        {
            lock (drafts) drafts[DraftPath(project, local)] = text;
        }

        public void Save(ProjectContext project, bool local, string text)
        {
            string path = DraftPath(project, local);
            lock (drafts)
            {
                drafts[path] = text;
                Json.SaveAtomic(path, text);
            }
        }

        internal static string DraftPath(ProjectContext project, bool local)
        {
            string directory = project == null ? AppPaths.DataDir : project.TiaDataRoot;
            return Path.Combine(directory, local ? "tia-requirement-local.json" : "tia-requirement.json");
        }
    }
}
