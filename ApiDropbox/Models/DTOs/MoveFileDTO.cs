using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class MoveFileDTO
    {
        public int file_id { get; set; }
        public int? new_folder_id { get; set; }  // null = root
        public int user_id { get; set; }  // ← ADD THIS
    }
}