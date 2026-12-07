using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class ChangePasswordDTO
    {
        public string current_password { get; set; }
        public string new_password { get; set; }
    }
}