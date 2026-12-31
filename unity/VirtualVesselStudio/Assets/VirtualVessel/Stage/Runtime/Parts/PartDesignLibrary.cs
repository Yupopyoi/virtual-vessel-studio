using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VirtualVessel.Diagnostics.Logging;

namespace VirtualVessel.Stage
{
    /// <summary>The designs parts can use (stream parts detailed design 4): for now those that come with the application.</summary>
    internal sealed class PartDesignLibrary
    {
        public const string ResourceFolder = "StreamParts/Designs/";

        /// <summary>In the order offered; the first of a kind is its default.</summary>
        public static readonly IReadOnlyList<string> BuiltInIds = new[]
        {
            "builtin-clock-dark",
            "builtin-clock-light",
            "builtin-clock-time-above-dark",
            "builtin-clock-time-above-light",
            "builtin-clock-date-above-dark",
            "builtin-clock-date-above-light",
            "builtin-elapsed-dark",
            "builtin-elapsed-light",
            "builtin-telop-dark",
            "builtin-telop-light",
        };

        private readonly List<PartDesign> _designs;

        public PartDesignLibrary(IEnumerable<PartDesign> designs)
        {
            _designs = designs.ToList();
            Infos = _designs.Select(design => new PartDesignInfo(design.Id, design.Kind, PartRecoloring.ColorsOf(design))).ToArray();
        }

        public IReadOnlyList<PartDesignInfo> Infos { get; }

        public static PartDesignLibrary LoadBuiltIn(ILog log)
        {
            var designs = new List<PartDesign>();
            foreach (string id in BuiltInIds)
            {
                PartDesign design = PartDesignReader.Read(id, Resources.Load<TextAsset>(ResourceFolder + id)?.text, out string problem);
                if (design == null)
                {
                    log?.Error($"The built-in design {id} cannot be used: {problem}");
                    continue;
                }

                designs.Add(design);
            }

            return new PartDesignLibrary(designs);
        }

        /// <summary>
        /// The design of a part; the default of its kind when its own is not there or is for another kind. Null when
        /// the kind has none, as pictures.
        /// </summary>
        public PartDesign For(StreamPart part)
        {
            return _designs.Find(design => design.Id == part.DesignId && design.Kind == part.Kind)
                ?? _designs.Find(design => design.Kind == part.Kind);
        }
    }
}
