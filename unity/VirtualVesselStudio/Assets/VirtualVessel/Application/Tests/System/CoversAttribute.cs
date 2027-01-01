using System;
using NUnit.Framework;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>
    /// The item of the system integration test document a test covers, such as "RS-03". It is written to the results
    /// file as the property "Item", from which the run script makes the record.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class CoversAttribute : PropertyAttribute
    {
        public CoversAttribute(string item)
            : base("Item", item)
        {
        }
    }
}
