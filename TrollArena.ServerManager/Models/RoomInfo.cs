namespace ServerManager.Models
{
    public class RoomInfo
    {
        public string RoomId { get; set; } = "";
        public string ServerIp { get; set; } = "127.0.0.1";
        public int Port { get; set; } 
        public string Status { get; set; } = "Allocated";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}