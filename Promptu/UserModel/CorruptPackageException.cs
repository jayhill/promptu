using System;
using System.Collections.Generic;
using System.Text;

namespace ZachJohnson.Promptu.UserModel
{
    internal class CorruptPackageException : Exception
    {
        public CorruptPackageException()
        {
        }

        public CorruptPackageException(string message)
            : base(message)
        {
        }

        public CorruptPackageException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }
}
