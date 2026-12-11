using System;
using System.Windows.Forms;

using Ex1_Person;

namespace Ex2_ModelOne2One
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
         static void Main()
         {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            InitaliseDb();
            Application.Run(new FrmOne2One());

         }
         static void InitaliseDb()
         {
            using (var db = new EFModelOne2One())
            {
               db.Database.Log = Logger.Log;

               db.Database.CreateIfNotExists();
             }
         }
    }
}