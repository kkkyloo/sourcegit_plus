using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Commits a set of working-copy changes onto a local branch that is not checked out.
    ///
    ///     The branch tree is loaded into a scratch index (GIT_INDEX_FILE), the selected paths are
    ///     written into it, and the resulting tree is committed with the branch tip as its only
    ///     parent. The real index and the working copy are never touched.
    /// </summary>
    public class DirectCommit : Command
    {
        public DirectCommit(string repo, string branch, List<Models.Change> changes, string message)
        {
            WorkingDirectory = repo;
            Context = repo;

            _branch = branch;
            _changes = changes;
            _message = message;
        }

        /// <summary>
        ///     Paths the target branch holds a different version of than HEAD does. Committing
        ///     those replaces work that only exists on that branch, so the caller confirms first.
        /// </summary>
        public List<string> FindOverwrites()
        {
            var overwrites = new List<string>();
            foreach (var change in _changes)
            {
                // `diff --quiet` exits non-zero when the two revisions differ for this path.
                if (!Read($"diff --quiet HEAD {_branch} -- \"{change.Path}\"").IsSuccess)
                    overwrites.Add(change.Path);
            }

            return overwrites;
        }

        public async Task<bool> RunAsync()
        {
            var index = Path.Combine(Path.GetTempPath(), $"sourcegit_index_{Guid.NewGuid():N}");

            try
            {
                return await CommitAsync(index).ConfigureAwait(false);
            }
            finally
            {
                Envs.Remove("GIT_INDEX_FILE");

                if (File.Exists(index))
                    File.Delete(index);
            }
        }

        private async Task<bool> CommitAsync(string index)
        {
            if (!await ExecuteAsync($"read-tree {_branch}", index).ConfigureAwait(false))
                return false;

            foreach (var change in _changes)
            {
                var path = change.Path;
                if (change.WorkTree == Models.ChangeState.Deleted || change.Index == Models.ChangeState.Deleted)
                {
                    if (!await ExecuteAsync($"update-index --force-remove -- \"{path}\"", index).ConfigureAwait(false))
                        return false;

                    continue;
                }

                var hashed = Read($"hash-object -w -- \"{path}\"");
                if (!hashed.IsSuccess || string.IsNullOrWhiteSpace(hashed.StdOut))
                {
                    RaiseException($"Failed to hash '{path}'. {hashed.StdErr}");
                    return false;
                }

                // git splits --cacheinfo on the first two commas only, so a path containing
                // a comma still round-trips correctly here.
                var arg = $"{GetFileMode(path)},{hashed.StdOut.Trim()},{path}";
                if (!await ExecuteAsync($"update-index --add --cacheinfo \"{arg}\"", index).ConfigureAwait(false))
                    return false;
            }

            var tree = Read("write-tree", index);
            if (!tree.IsSuccess || string.IsNullOrWhiteSpace(tree.StdOut))
            {
                RaiseException($"Failed to write tree. {tree.StdErr}");
                return false;
            }

            var commit = CreateCommit(tree.StdOut.Trim());
            if (commit == null)
                return false;

            // Resolve the tip we based the commit on and pass it as the expected old value, so a
            // branch that moved while the dialog was open fails the update instead of losing work.
            var tip = Read($"rev-parse refs/heads/{_branch}");
            if (!tip.IsSuccess || string.IsNullOrWhiteSpace(tip.StdOut))
            {
                RaiseException($"Failed to resolve '{_branch}'. {tip.StdErr}");
                return false;
            }

            return await ExecuteAsync($"update-ref refs/heads/{_branch} {commit} {tip.StdOut.Trim()}").ConfigureAwait(false);
        }

        private string CreateCommit(string tree)
        {
            var messageFile = Path.Combine(Path.GetTempPath(), $"sourcegit_msg_{Guid.NewGuid():N}");

            try
            {
                File.WriteAllText(messageFile, _message);

                var created = Read($"commit-tree {tree} -p {_branch} -F \"{messageFile}\"");
                if (created.IsSuccess && !string.IsNullOrWhiteSpace(created.StdOut))
                    return created.StdOut.Trim();

                RaiseException($"Failed to create commit. {created.StdErr}");
                return null;
            }
            finally
            {
                if (File.Exists(messageFile))
                    File.Delete(messageFile);
            }
        }

        /// <summary>
        ///     Preserve the mode the path already has on the target branch, falling back to HEAD
        ///     and finally to a plain non-executable file for newly added paths.
        /// </summary>
        private string GetFileMode(string path)
        {
            return ReadModeFrom(_branch, path) ?? ReadModeFrom("HEAD", path) ?? "100644";
        }

        private string ReadModeFrom(string revision, string path)
        {
            var rs = Read($"ls-tree {revision} -- \"{path}\"");
            if (!rs.IsSuccess || string.IsNullOrWhiteSpace(rs.StdOut))
                return null;

            var mode = rs.StdOut.Split(' ', 2)[0];
            return mode.Length == 6 ? mode : null;
        }

        private Result Read(string args, string index = null)
        {
            Args = args;
            UseIndex(index);
            return ReadToEnd();
        }

        private async Task<bool> ExecuteAsync(string args, string index = null)
        {
            Args = args;
            UseIndex(index);
            return await ExecAsync().ConfigureAwait(false);
        }

        private void UseIndex(string index)
        {
            if (index == null)
                Envs.Remove("GIT_INDEX_FILE");
            else
                Envs["GIT_INDEX_FILE"] = index;
        }

        private readonly string _branch;
        private readonly List<Models.Change> _changes;
        private readonly string _message;
    }
}
