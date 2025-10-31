using System;
using System.ComponentModel.DataAnnotations;

namespace Sistema_Gestion_MEP.Models
{
    public class Term
    {
        public int Id { get; set; }
        public int Year { get; set; }
        public string Label { get; set; }
        public int OrderInYear { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }
}
