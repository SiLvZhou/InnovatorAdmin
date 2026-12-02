using Innovator.Client;
using System.Threading;
using System.Threading.Tasks;

namespace InnovatorAdmin.Scripts
{
  internal interface ICancellableScript
  {
    Task<string> ExecuteAsync(IAsyncConnection connection, CancellationToken cancellation);
  }
}
