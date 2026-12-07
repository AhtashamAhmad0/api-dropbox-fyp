using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class RenameFolderDTO
    {
        

        public int folder_id { get; set; }
        public string new_name { get; set; }
        public int user_id { get; set; }

    }
}