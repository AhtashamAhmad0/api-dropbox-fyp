using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class RestoreTrashDTO
    {
        public int trash_id { get; set; }
        public string item_type { get; set; }
        public int original_id { get; set; }
        public int user_id { get; set; }
    }
}