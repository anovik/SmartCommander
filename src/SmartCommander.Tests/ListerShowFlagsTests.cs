using SmartCommander.Plugins;
using System;
using Xunit;

namespace SmartCommander.Tests
{
    public class ListerShowFlagsTests
    {
        [Fact]
        public void NoOptions_NoFlags()
        {
            Assert.Equal(0, ListerShowFlags.From(false, false, false, false, false));
        }

        [Fact]
        public void EachOption_SetsItsSdkValue()
        {
            Assert.Equal(1, ListerShowFlags.From(true, false, false, false, false));
            Assert.Equal(2, ListerShowFlags.From(false, true, false, false, false));
            Assert.Equal(64, ListerShowFlags.From(false, false, false, true, false));
        }

        [Fact]
        public void FitLargerOnly_OnlyTogetherWithFitToWindow()
        {
            Assert.Equal(0, ListerShowFlags.From(false, false, true, false, false));
            Assert.Equal(2 | 32, ListerShowFlags.From(false, true, true, false, false));
        }

        [Fact]
        public void DarkMode_SetsDarkFlag_NativeOnlyOnWindows10_1809()
        {
            int flags = ListerShowFlags.From(false, false, false, false, true);
            Assert.Equal(128, flags & 128);
            bool expectNative = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763);
            Assert.Equal(expectNative, (flags & 256) != 0);
        }

        [Fact]
        public void AllOptions_Combine()
        {
            int flags = ListerShowFlags.From(true, true, true, true, false);
            Assert.Equal(1 | 2 | 32 | 64, flags);
        }
    }
}
