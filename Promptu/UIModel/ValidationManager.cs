// Copyright 2022 Zach Johnson
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

namespace ZachJohnson.Promptu.UIModel
{
    using System;
    using System.Windows.Threading;

    internal sealed class ValidationManager : IDisposable
    {
        // The validation handlers read editor controls and update feedback on the UI thread.
        private readonly DispatcherTimer timer;

        public ValidationManager(int numberOfSecondsToValidationAfterChange)
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(numberOfSecondsToValidationAfterChange) };
            timer.Tick += Validate;
        }

        public event EventHandler TimeToValidate;

        public void NotifyChangeHappened()
        {
            timer.Stop();
            timer.Start();
        }

        private void Validate(object sender, EventArgs e)
        {
            timer.Stop();
            TimeToValidate?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            timer.Stop();
            timer.Tick -= Validate;
        }
    }
}
