using System;

namespace VirtualVessel.Core.Errors
{
    /// <summary>
    /// A failure with a message for the user, given as a string table key. Other exceptions show the
    /// general failure message.
    /// </summary>
    public sealed class UserFacingException : Exception
    {
        public UserFacingException(string messageKey, string developerMessage = null, Exception innerException = null)
            : base(developerMessage ?? messageKey, innerException)
        {
            MessageKey = messageKey ?? throw new ArgumentNullException(nameof(messageKey));
        }

        public string MessageKey { get; }
    }
}
