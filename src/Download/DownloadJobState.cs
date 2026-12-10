using System;

namespace GhBooster
{
    /// <summary>
    /// P3：下载任务状态机。所有 job.Status 赋值都从这里（及 DownloadJob.SetState）发出，
    /// 引擎只发事件（Probing/Downloading/Paused/Canceled/Failed/Completed/Queued），
    /// 便于「全文搜索 job.Status 赋值只在状态机文件出现」。
    /// </summary>
    public static class DownloadJobState
    {
        public static bool IsTerminal(JobStatus s)
        {
            return s == JobStatus.Completed || s == JobStatus.Failed || s == JobStatus.Canceled;
        }

        /// <summary>统一的赋值入口（唯一会写 job.Status 的地方）。</summary>
        public static void Set(DownloadJob job, JobStatus status, string message)
        {
            if (job == null) return;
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
