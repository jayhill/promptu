using System;
using System.Collections.Generic;
using System.Text;

namespace ZachJohnson.Promptu.UserModel
{
    internal class LockedProfileException : Exception
    {
        public LockedProfileException()
        {
        }

        public LockedProfileException(string message)
            : base(message)
        {
        }

        public LockedProfileException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }
}
