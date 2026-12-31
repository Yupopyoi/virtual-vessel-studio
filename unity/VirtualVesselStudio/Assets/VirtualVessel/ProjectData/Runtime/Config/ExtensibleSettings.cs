using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VirtualVessel.ProjectData.Config
{
    /// <summary>
    /// The base of a settings object kept in a list: fields this version does not know stay with it and are written
    /// back. <see cref="ConfigFileStore{T}"/> keeps unknown fields of nested objects by itself, but replaces lists whole.
    /// </summary>
    public abstract class ExtensibleSettings
    {
        [JsonExtensionData]
        private IDictionary<string, JToken> _unknown;

        /// <summary>A copy with its own unknown fields. Lists and objects of the derived class are still shared.</summary>
        protected ExtensibleSettings CloneFields()
        {
            var copy = (ExtensibleSettings)MemberwiseClone();
            copy._unknown = _unknown?.ToDictionary(pair => pair.Key, pair => pair.Value?.DeepClone());
            return copy;
        }
    }
}
