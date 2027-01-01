using System.Collections.Generic;

namespace VirtualVessel.Updates
{
    /// <summary>
    /// The public keys whose signatures this version accepts (app update detailed design 5). Made by
    /// <c>tools/release/update-key.ps1 -Create</c>, which prints the line to put here; the private halves never leave
    /// the maintainer's PC. A release signed with a new key reaches only versions that list it, so a new one is added
    /// a release before it is used.
    /// </summary>
    public static class UpdateKeys
    {
        public static readonly IReadOnlyList<UpdateKey> Accepted = new[]
        {
            new UpdateKey("w/vvjIy/gR81Dtm+d7xotnJUTakK4CGewf4dtIO8FPc5t2xkqeOSGNftT9hOB3SlK9IHVkOcS4CdO1VnFKJXchYhpJEqVXPy03c9RZ67KtiW1GKf9tsDpl+jKAQnOKcRttI2rf1VzA0aXb8YOHrjZ6pqzeq36ngb866kkwfMNufxx99wbQtDfSCaLWOiN10dfavrTvr0TgyhEBaBNXeAHzlqfGhojRJSvhPWkB4o3mEYU0AolQWKVgeosf18c7Sm+xO8Hcm+v71nl/2Nct18RHv+4PA42i8uIi3FvaM97rEwO8e+zBpJuzGEyaggSa49D4nY18MA1yrjQeEA7kmLMfIeKPhB2vy6mNGanXwjGsqCSONtrgMsO3RZ0xXPsVew56b9ffjmoJgGzd/+8ggvlG+tArRD6GX91u9K5RAUFleHbIldKHING/i+fpHMotjCbYSRn+f3yB9ac/vDMDxfZEHspgTwG/mCavxHsd23tl3itdScQr+H3G3BSw9dyus9", "AQAB"),
        };
    }
}
