using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class MoveFolderDTO
    {
        public int folder_id { get; set; }
        public int? new_parent_id { get; set; }
        public int user_id { get; set; }
    }
}