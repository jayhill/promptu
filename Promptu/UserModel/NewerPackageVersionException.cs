using System;
using System.Collections.Generic;
using System.Text;

namespace ZachJohnson.Promptu.UserModel
{
    internal class NewerPackageVersionException : Exception
    {
        public NewerPackageVersionException()
        {
        }

        public NewerPackageVersionException(string message)
            : base(message)
        {
        }

        public NewerPackageVersionException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }
}
