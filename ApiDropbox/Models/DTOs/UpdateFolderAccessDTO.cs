using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class UpdateFolderAccessDTO
    {
        public int folder_id { get; set; }
        public int shared_to { get; set; }
        public string access { get; set; } // view/edit
    }
}