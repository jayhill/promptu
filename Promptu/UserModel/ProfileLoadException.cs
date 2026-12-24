using System;
using System.Collections.Generic;
using System.Text;

namespace ZachJohnson.Promptu.UserModel
{
    internal class ProfileLoadException : Exception
    {
        public ProfileLoadException()
        {
        }

        public ProfileLoadException(string message)
            : base(message)
        {
        }

        public ProfileLoadException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }
}
