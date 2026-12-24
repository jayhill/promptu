using System;
using System.Collections.Generic;
using System.Text;

namespace ZachJohnson.Promptu
{
    internal class OopsTryThatAgainException : Exception
    {
        public OopsTryThatAgainException() { }
        public OopsTryThatAgainException(string message) : base(message) { }
        public OopsTryThatAgainException(string message, Exception inner) : base(message, inner) { }
    }
}
