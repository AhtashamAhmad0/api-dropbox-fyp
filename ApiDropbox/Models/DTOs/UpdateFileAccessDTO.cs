using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class UpdateFileAccessDTO
    {
        public int file_id { get; set; }
        public int shared_to { get; set; }
        public string access { get; set; } // "view" or "edit"
    }
}