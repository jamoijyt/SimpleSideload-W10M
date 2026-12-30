using System;
using System.Threading.Tasks;

namespace Sideload.Core
{
    // Stands in for a phone, for tests on a PC. What happens depends on the file's name.
    public sealed class PretendInstaller : IInstaller
    {
        public Task<bool> CanInstallAsync() { return Task.FromResult(true); }

        public async Task<Result> InstallAsync(Item item, Action<string> step, Action<double> progress)
        {
            if (item.Info == null && item.Kind == Kind.Package) item.Info = await Details.ReadAsync(item);
            step("installing");
            int steps = (int)Math.Min(40, 8 + item.Size / 200000);
            for (int i = 1; i <= steps; i++) { await Task.Delay(50); progress(i / (double)steps); }
            if (item.Name.Contains("untrusted")) return new Result { Outcome = Outcome.Failed, Code = unchecked((int)0x800B0109), Text = Problems.Explain(unchecked((int)0x800B0109), null) };
            if (item.Kind == Kind.Certificate) return new Result { Outcome = Outcome.HandedOver, Text = "opened in the phone's certificate installer" };
            return new Result { Outcome = Outcome.Installed };
        }
    }
}
