namespace SaaSPlatform.Application.DTOS.Tasks
{
    public class TaskSummaryDto
    {
        public int Total { get; set; }
        public int Todo { get; set; }
        public int InProgress { get; set; }
        public int Completed { get; set; }
    }
}

