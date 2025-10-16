using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Data.SqlClient;
using System.Configuration;
using System.Xml.Linq;
using DevExpress.XtraEditors;
namespace ShamanDBUpgrader
{
    public partial class Form1 : Form
    {
        
        public Form1()
        {
            InitializeComponent();
        }

        private SqlConnection openConnection(SqlConnection cnn)
        {
            try
            {
                cnn.Open();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }

            return cnn;
        }

        private string getIndexCreateScript(string idxName, string idxDescription, string idxKeys, string tblName){

            //Creo el script para el índice, y con estos datos lo agrego al xml.
            //Desde el cliente voy a verificar si el Constraint_Name existe, y sino, ejecuto este script.
            bool isUnique;
            string retCreateScript = "";
            string strKeys = "";
            //Armo vector con todas las keys que tenga ese índice (están separados por coma en el campo)
            string[] vIdxKeys = idxKeys.Split(',');
            
            //Verifico si el índice es único, porque va a cambiar el script dependiendo de esto.
            isUnique = idxDescription.Contains("unique") ?  true : false ;

            //Armo bucle dependiendo de si la columna la ordeno DESC o ASC. Si me viene p ej Nombre(-) es DESC, sino, es ASC.
            foreach (var idxKey in vIdxKeys)
            {
                string lclOrderKey = idxKeys.Contains("(") ? "DESC" : "ASC";
                string[] lclVKey = idxKey.Split('(');
                if (strKeys == "")
                {
                    strKeys = lclVKey[0] + " " + lclOrderKey;
                }
                else
                {
                    strKeys += "," + lclVKey[0] + " " + lclOrderKey;
                }
            }
            
            //Armo el script final y lo devuelvo
            if (isUnique)
            {
                retCreateScript = "CREATE UNIQUE INDEX " + idxName + " ON " + tblName + " (" + strKeys + ")"; 
            }
            else
            {
                retCreateScript = "CREATE INDEX " + idxName + " ON " + tblName + " (" + strKeys + ")";
            }

            return retCreateScript;

        }

        private string getFKCreateScript(string K_Table, string FK_Column, string PK_Column, string PK_Table, string Constraint_Name, string u_rule, string d_rule)
        {
            //Creo el script para la foreign key, y con estos datos lo agrego al xml.
            //Desde el cliente voy a verificar si el Constraint_Name existe, y sino, ejecuto este script.
            string retCreateScript = "ALTER TABLE " + K_Table + " ADD CONSTRAINT " + Constraint_Name + " FOREIGN KEY (" + FK_Column + ") REFERENCES " +
                                        PK_Table + "(" + PK_Column + ") ON DELETE " + d_rule + " ON UPDATE " + u_rule ;

            return retCreateScript;
        }

        private void btnCrearXML_Click(object sender, EventArgs e)
        {

            // -> Abro conexión
            var cnnString = ConfigurationManager.ConnectionStrings["cnnString"].ConnectionString;
            SqlConnection myConnection = new SqlConnection(cnnString);
            myConnection = openConnection(myConnection);
            
            try
            {
                List<String> lstTablas = new List<String>();
                SqlDataReader readerColumnas = null;
                SqlDataReader readerTablas = null;
                SqlDataReader readerForeignKeys = null;
                SqlDataReader readerIndexes = null;
                SqlCommand cmdTablas = new SqlCommand("SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES " +
                                                       "WHERE TABLE_TYPE = 'BASE TABLE' AND TABLE_NAME <> '__MigrationHistory' " +
                                                       "ORDER BY TABLE_NAME", myConnection);
                // -> Lleno readerTablas con los nombres de las tablas de la DB
                readerTablas = cmdTablas.ExecuteReader();
                while (readerTablas.Read())
                {
                    // -> Guardo los nombres de las tablas en una lista
                    var tableName = readerTablas["TABLE_NAME"].ToString();
                    lstTablas.Add(tableName);
                }

                readerTablas.Close();

                // -> Creo XML y voy creando los nodos
                XDocument xmlDoc = new XDocument();
                XElement elmTotal = new XElement("BD");
             
                XElement elmScripts = new XElement("Scripts");

                foreach (var ctrl in gpScripts.Controls.OfType<TextEdit>().Reverse())
                {
                    if (!ctrl.Text.Equals(""))
                    {
                        XElement xmlScript = new XElement("Script", ctrl.Text);
                        elmScripts.Add(xmlScript);
                    }                   
                }

                XElement elmTablas = new XElement("Tablas");

                pgActShaman.Properties.Step = 1;
                pgActShaman.Properties.PercentView = true;
                pgActShaman.Properties.Maximum = lstTablas.Count();
                pgActShaman.Properties.Minimum = 0;

                foreach (var tbl in lstTablas)
                {
                    XElement xmlTabla = new XElement("Tabla");     
                    XElement elmNombre = new XElement("Nombre", tbl);
                    XElement elmForeignKeys = new XElement("ForeignKeys");
                    XElement elmIndexes = new XElement("Indexes");

                    SqlCommand cmdIndexes = new SqlCommand("exec sp_helpindex '" + tbl + "'", myConnection);

                    readerIndexes = cmdIndexes.ExecuteReader();
                    while (readerIndexes.Read())
                    {
                        XElement elmIndex = new XElement("Index");
                        var idxName = readerIndexes["index_name"].ToString();
                        var idxDescription = readerIndexes["index_description"].ToString();
                        var idxKeys = readerIndexes["index_keys"].ToString();
                        var idxCreateScript = getIndexCreateScript(idxName, idxDescription, idxKeys,tbl);
                        elmIndex.Add(new XElement("Idx_Name",idxName), new XElement("Idx_Script", idxCreateScript));
                        elmIndexes.Add(elmIndex);
                    }

                    SqlCommand cmdForeignKeys = new SqlCommand("SELECT K_Table = FK.TABLE_NAME, FK_Column = CU.COLUMN_NAME," +
                                                 "PK_Table = PK.TABLE_NAME, PK_Column = PT.COLUMN_NAME, Constraint_Name = C.CONSTRAINT_NAME, " +
                                                 "U_Rule = C.UPDATE_RULE, D_Rule = C.DELETE_RULE " + 
                                                 "FROM INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS C " +
                                                 "INNER JOIN INFORMATION_SCHEMA.TABLE_CONSTRAINTS FK ON C.CONSTRAINT_NAME = FK.CONSTRAINT_NAME " +
                                                 "INNER JOIN INFORMATION_SCHEMA.TABLE_CONSTRAINTS PK ON C.UNIQUE_CONSTRAINT_NAME = PK.CONSTRAINT_NAME " +
                                                 "INNER JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE CU ON C.CONSTRAINT_NAME = CU.CONSTRAINT_NAME " +
                                                 "INNER JOIN ( SELECT i1.TABLE_NAME, i2.COLUMN_NAME FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS i1 " +
                                                             "INNER JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE i2 ON i1.CONSTRAINT_NAME = i2.CONSTRAINT_NAME " +
                                                             "WHERE i1.CONSTRAINT_TYPE = 'PRIMARY KEY') PT ON PT.TABLE_NAME = PK.TABLE_NAME " +
                                                 "WHERE FK.TABLE_NAME = '"+ tbl +"'", myConnection);

                    readerForeignKeys = cmdForeignKeys.ExecuteReader();

                    while (readerForeignKeys.Read())
                    {
                        XElement elmForeignKey = new XElement("ForeignKey");
                        var K_Table = readerForeignKeys["K_Table"].ToString();
                        var FK_Column = readerForeignKeys["FK_Column"].ToString();
                        var PK_Table = readerForeignKeys["PK_Table"].ToString();
                        var PK_Column = readerForeignKeys["PK_Column"].ToString();
                        var Constraint_Name = readerForeignKeys["Constraint_Name"].ToString();
                        var U_Rule = readerForeignKeys["U_Rule"].ToString();
                        var D_Rule = readerForeignKeys["D_Rule"].ToString();

                        var fkCreateScript = getFKCreateScript(K_Table, FK_Column, PK_Column, PK_Table, Constraint_Name, U_Rule, D_Rule);

                        elmForeignKey.Add(new XElement("Constraint_Name", Constraint_Name),new XElement("FK_Script",fkCreateScript));
                        elmForeignKeys.Add(elmForeignKey);

                    }

                    XElement elmColumnas = new XElement("Columnas");

                    SqlCommand cmdColumnas = new SqlCommand("SELECT DATA_TYPE, COLUMN_NAME, CHARACTER_MAXIMUM_LENGTH," + 
                                                            "NUMERIC_PRECISION, NUMERIC_SCALE, IS_NULLABLE, COLUMN_DEFAULT " +
                                                            "FROM INFORMATION_SCHEMA.COLUMNS WHERE " +
                                                            "TABLE_NAME = '" + tbl + "'",
                                                             myConnection);
                    // -> Lleno readerColumnas con las columnas de la tabla
                    readerColumnas = cmdColumnas.ExecuteReader();
                    while (readerColumnas.Read())
                    {
                        // -> Para cada columna guardo varios atributos
                        XElement elmCol = new XElement("Columna");
                        var columnName = readerColumnas["COLUMN_NAME"].ToString();
                        var maxLength = readerColumnas["CHARACTER_MAXIMUM_LENGTH"].ToString() == "-1" ? "MAX" : readerColumnas["CHARACTER_MAXIMUM_LENGTH"].ToString();
                        var nPrecision = readerColumnas["NUMERIC_PRECISION"].ToString();
                        var nScale = readerColumnas["NUMERIC_SCALE"].ToString();
                        var columnType = readerColumnas["DATA_TYPE"].ToString();
                        var isNullable = readerColumnas["IS_NULLABLE"].ToString();
                        var defValue = readerColumnas["COLUMN_DEFAULT"].ToString();

                        elmCol.Add(new XElement("Nombre", columnName), new XElement("Tipo", columnType),
                                    new XElement("MaxLength", maxLength), new XElement("NumScale", nScale),
                                    new XElement("NumPrecision", nPrecision ), new XElement("IsNullable",isNullable),
                                    new XElement("Default",defValue));
                        elmColumnas.Add(elmCol);
                    }
                    // -> Agrego nodos según orden
                    xmlTabla.Add(elmNombre);
                    xmlTabla.Add(elmColumnas);
                    xmlTabla.Add(elmForeignKeys);
                    xmlTabla.Add(elmIndexes);
                    elmTablas.Add(xmlTabla);

                    readerColumnas.Close();
                    readerColumnas = null;

                    pgActShaman.PerformStep();
                    pgActShaman.Update();
                }

                elmTotal.Add(elmTablas);
                elmTotal.Add(elmScripts);


                xmlDoc.Add(elmTotal);
             
                // -> Guardo el XML
                xmlDoc.Save("\\\\bdc01\\ftp paramedic\\express\\shamandb.xml");
                
                xmlDoc.Save("\\\\192.168.0.240\\updater\\shamandb.xml");
                

                MessageBox.Show("Finalizó la exportación del esquema de la base de datos");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }

        }
    }
}
