using System;
using System.Collections.Generic;

namespace VirtualVessel.Application.Updates
{
    /// <summary>
    /// The public keys whose signatures this version accepts (app update detailed design 5). Made by
    /// <c>tools/release/update-key.ps1 -Create</c>, which prints the line to put here; the private halves never leave
    /// the maintainer's PC. A release signed with a new key reaches only versions that list it, so a new one is added
    /// a release before it is used.
    /// </summary>
    public static class UpdateKeys
    {
        public static readonly IReadOnlyList<UpdateKey> Accepted = Array.Empty<UpdateKey>();
    }
}
