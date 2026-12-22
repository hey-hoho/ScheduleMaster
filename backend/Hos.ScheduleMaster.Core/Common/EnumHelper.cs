using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Common
{
    public class EnumHelper
    {
        /// <summary>
        /// Get the description of an enum value
        /// </summary>
        /// <param name="value">Enum value</param>
        /// <returns></returns>
        /// Usage: int value = 1;GetEnumDescription((MyEnum)value)
        public static string GetEnumDescription(Enum value)
        {
            try
            {
                FieldInfo fi = value.GetType().GetField(value.ToString());
                DescriptionAttribute[] attributes = (DescriptionAttribute[])fi.GetCustomAttributes(typeof(DescriptionAttribute), false);
                if (attributes != null && attributes.Length > 0)
                {
                    return attributes[0].Description;
                }
                else
                {
                    return value.ToString();
                }
            }
            catch (Exception)
            {
                return string.Empty;
            }

        }

        /// <summary>
        /// Get the description of an enum value
        /// </summary>
        /// <param name="enumType">Enum type</param>
        /// <param name="typeValue">Enum value</param>
        /// <returns></returns>
        public static string GetEnumDescription(Type enumType, int typeValue)
        {
            Type typeDescription = typeof(DescriptionAttribute);
            System.Reflection.FieldInfo[] fields = enumType.GetFields();
            string strText = string.Empty;

            foreach (FieldInfo field in fields)
            {
                if (field.FieldType.IsEnum)
                {
                    if (typeValue == ((int)enumType.InvokeMember(field.Name, BindingFlags.GetField, null, null, null)))
                    {
                        object[] arr = field.GetCustomAttributes(typeDescription, true);
                        if (arr.Length > 0)
                        {
                            DescriptionAttribute aa = (DescriptionAttribute)arr[0];
                            strText = aa.Description;
                        }
                        else
                        {
                            strText = field.Name;
                        }
                        break;
                    }
                }
            }
            return strText;
        }

        /// <summary>
        /// Get a value dictionary of the enum type
        /// </summary>
        /// <param name="enu">Enum type</param>
        /// <returns></returns>
        public static Dictionary<string, int> GetEnumData(Type enu)
        {
            Dictionary<string, int> list = new Dictionary<string, int>();
            var array = Enum.GetValues(enu);
            foreach (var item in array)
            {
                int value = (int)item;
                list.Add(GetEnumDescription(enu, value), value);
            }
            return list;
        }
    }
}
