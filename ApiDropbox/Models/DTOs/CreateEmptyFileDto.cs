using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class CreateEmptyFileDto
    {
        public string name { get; set; }
        public string type { get; set; }
        public int user_id { get; set; }
        public int? folder_id { get; set; }
    }
}