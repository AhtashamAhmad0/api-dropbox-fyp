using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class MoveToTrashDTO
    {
        public string item_type { get; set; }   // "file" | "folder"
        public int original_id { get; set; }
        public string name { get; set; }
        public int user_id { get; set; }
    }
}