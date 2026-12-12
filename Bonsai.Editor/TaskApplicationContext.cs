using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bonsai.Editor
{
    sealed class TaskApplicationContext : ApplicationContext
    {
        public TaskApplicationContext(Task task)
        {
            task.ContinueWith(_ => Application.Exit(), TaskScheduler.FromCurrentSynchronizationContext());
        }
    }
}
