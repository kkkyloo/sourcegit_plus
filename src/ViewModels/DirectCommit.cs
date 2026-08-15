using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class DirectCommit : Popup
    {
        public List<Models.Branch> Branches { get; }

        [Required(ErrorMessage = "Commit message is required!")]
        public string Message
        {
            get => _message;
            set => SetProperty(ref _message, value, true);
        }

        public Models.Branch SelectedBranch
        {
            get => _selectedBranch;
            set => SetProperty(ref _selectedBranch, value);
        }

        public bool DiscardAfterCommit
        {
            get => _discardAfterCommit;
            set => SetProperty(ref _discardAfterCommit, value);
        }

        public bool HasOverwrites
        {
            get => _hasOverwrites;
            private set => SetProperty(ref _hasOverwrites, value);
        }

        public bool ForceOverwrite
        {
            get => _forceOverwrite;
            set => SetProperty(ref _forceOverwrite, value);
        }

        public List<string> Overwrites
        {
            get => _overwrites;
            private set => SetProperty(ref _overwrites, value);
        }

        public DirectCommit(Repository repo, List<Models.Change> changes)
        {
            _repo = repo;
            _changes = changes;

            // Only branches that are not checked out anywhere. Moving the ref of a branch that
            // has a working copy attached would leave that copy reporting the commit as reverted.
            Branches = new List<Models.Branch>();
            foreach (var b in repo.Branches)
            {
                if (b.IsLocal && !b.IsCurrent && !b.HasWorktree)
                    Branches.Add(b);
            }

            if (Branches.Count > 0)
                SelectedBranch = Branches[0];
        }

        public override async Task<bool> Sure()
        {
            if (SelectedBranch == null || !Check())
                return false;

            using var lockWatcher = _repo.LockWatcher();

            var log = _repo.CreateLog($"Commit directly to '{SelectedBranch.Name}'");
            Use(log);

            var cmd = new Commands.DirectCommit(_repo.FullPath, SelectedBranch.Name, _changes, Message).Use(log);

            if (!ForceOverwrite)
            {
                ProgressDescription = "Checking target branch ...";

                var overwrites = cmd.FindOverwrites();
                if (overwrites.Count > 0)
                {
                    Overwrites = overwrites;
                    HasOverwrites = true;
                    ProgressDescription = string.Empty;
                    log.Complete();
                    return false;
                }
            }

            ProgressDescription = $"Committing to '{SelectedBranch.Name}' ...";

            var succ = await cmd.RunAsync();
            if (succ && DiscardAfterCommit)
            {
                ProgressDescription = "Discarding committed changes ...";
                await Commands.Discard.ChangesAsync(_repo.FullPath, _changes, log);
            }

            log.Complete();

            if (!succ)
                return false;

            _repo.MarkWorkingCopyDirtyManually();
            _repo.MarkBranchesDirtyManually();
            return true;
        }

        private readonly Repository _repo = null;
        private readonly List<Models.Change> _changes = null;
        private string _message = string.Empty;
        private Models.Branch _selectedBranch = null;
        private bool _discardAfterCommit = false;
        private bool _hasOverwrites = false;
        private bool _forceOverwrite = false;
        private List<string> _overwrites = [];
    }
}
