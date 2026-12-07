using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class CopyFileDTO
    {
        public int file_id { get; set; }
        public int uploader_id { get; set; }
        public int? new_folder_id { get; set; }
    }


}