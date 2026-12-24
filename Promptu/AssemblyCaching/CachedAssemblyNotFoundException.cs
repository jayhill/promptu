using System;
using System.Collections.Generic;
using System.Text;

namespace ZachJohnson.Promptu.AssemblyCaching
{
    internal class CachedAssemblyNotFoundException : Exception
    {
        public CachedAssemblyNotFoundException()
        {
        }

        public CachedAssemblyNotFoundException(string message)
            : base(message)
        {
        }

        public CachedAssemblyNotFoundException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }
}
