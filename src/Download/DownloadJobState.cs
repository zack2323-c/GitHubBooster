using System;
using System.Collections.Generic;

namespace GhBooster
{
    /// <summary>
    /// P3：下载任务状态机（带转移校验）。
    /// 所有 job.Status 赋值都从这里发出，引擎只发事件；
    /// 非法转移会被拒绝并写一条 warning 日志，避免「Completed → Downloading」这类脏状态。
    /// </summary>
    public static class DownloadJobState
    {
        static readonly Dictionary<JobStatus, JobStatus[]> Allowed = new Dictionary<JobStatus, JobStatus[]>
        {
            { JobStatus.Queued,      new[] { JobStatus.Probing, JobStatus.Downloading, JobStatus.Paused, JobStatus.Failed, JobStatus.Canceled, JobStatus.Completed } },
            { JobStatus.Probing,     new[] { JobStatus.Downloading, JobStatus.Paused, JobStatus.Failed, JobStatus.Canceled } },
            { JobStatus.Downloading, new[] { JobStatus.Paused, JobStatus.Completed, JobStatus.Failed, JobStatus.Canceled } },
            { JobStatus.Paused,      new[] { JobStatus.Downloading, JobStatus.Queued, JobStatus.Failed, JobStatus.Canceled } },
            { JobStatus.Completed,   new JobStatus[0] },
            // 失败/取消后允许重试（回到 Queued）
            { JobStatus.Failed,      new[] { JobStatus.Queued, JobStatus.Probing, JobStatus.Downloading, JobStatus.Completed } },
            { JobStatus.Canceled,    new[] { JobStatus.Queued, JobStatus.Failed, JobStatus.Completed } },
        };

        public static bool IsTerminal(JobStatus s)
        {
            return s == JobStatus.Completed || s == JobStatus.Failed || s == JobStatus.Canceled;
        }

        /// <summary>from → to 是否允许（同状态视为幂等，允许）。</summary>
        public static bool CanTransit(JobStatus from, JobStatus to)
        {
            if (from == to) return true;
            JobStatus[] next;
            if (!Allowed.TryGetValue(from, out next)) return true;   // 未登记的源状态不拦（保守）
            for (int i = 0; i < next.Length; i++) if (next[i] == to) return true;
            return false;
        }

        /// <summary>统一的赋值入口：非法转移会被拒绝并记日志。</summary>
        public static void Set(DownloadJob job, JobStatus status, string message)
        {
            if (job == null) return;
            if (!CanTransit(job.Status, status))
            {
                Util.Log("非法状态转移被拒绝：{0} → {1}（任务 {2}）", job.Status, status, job.Id);
                return;
            }
            job.Status = status;
            if (message != null) job.Message = message;
        }

        public static void Queued(DownloadJob job, string message) { Set(job, JobStatus.Queued, message); }
        public static void Probing(DownloadJob job, string message) { Set(job, JobStatus.Probing, message); }
        public static void Downloading(DownloadJob job, string message) { Set(job, JobStatus.Downloading, message); }
        public static void Paused(DownloadJob job, string message) { Set(job, JobStatus.Paused, message); }
        public static void Canceled(DownloadJob job, string message) { Set(job, JobStatus.Canceled, message); }
        public static void Failed(DownloadJob job, string message) { Set(job, JobStatus.Failed, message); }
        public static void Completed(DownloadJob job, string message) { Set(job, JobStatus.Completed, message); }
    }
}