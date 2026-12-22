using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Hos.ScheduleMaster.Core.Common
{
    public class ClassA
    {
        [MapperSetting(BindField = "Aa")]
        public string A { get; set; }

        [MapperSetting(Ignore = true)]
        public string B { get; set; }

        public int C { get; set; }
    }

    public class ClassB
    {
        public string Aa { get; set; }
        public string B { get; set; }
        public int C { get; set; }
        public bool D { get; set; }
    }

    public class MapperDemo
    {
        public void Demo()
        {
            ClassA a = new ClassA { A = "1", B = "2", C = 3 };
            //Option 1, returns a new object:
            ClassB b = ObjectMapper<ClassA, ClassB>.Convert(a);
            //b.D is False

            ClassB b1 = new ClassB { D = true };
            //Option 2, keeps the field values of the target object:
            ObjectMapper<ClassA, ClassB>.Convert(a, b1);
            //b.D is True
        }
    }

    /// <summary>
    /// Mapping settings attribute
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public class MapperSettingAttribute : Attribute
    {
        /// <summary>
        /// Name of the field to map to
        /// </summary>
        public string BindField;

        /// <summary>
        /// Whether to skip this field when mapping
        /// </summary>
        public bool Ignore;
    }

    /// <summary>
    /// Object mapper
    /// </summary>
    /// <typeparam name="T1"></typeparam>
    /// <typeparam name="T2"></typeparam>
    public class ObjectMapper<T1, T2> where T1 : new() where T2 : new()
    {
        public static T2 Convert(T1 t1)
        {
            T2 t2 = new T2();
            return Convert(t1, t2);
        }

        public static T2 Convert(T1 t1, T2 t2)
        {
            if (t1 == null) return t2;
            var dtoProperList = t1.GetType().GetProperties().Where(p => p.PropertyType.IsPublic == true).ToList();
            var entityProperList = t2.GetType().GetProperties().Where(p => p.PropertyType.IsPublic == true).ToList();
            foreach (System.Reflection.PropertyInfo pi in dtoProperList)
            {
                try
                {
                    string realName = pi.Name;
                    object[] cusAttrs = pi.GetCustomAttributes(typeof(MapperSettingAttribute), true);
                    if (cusAttrs.Length > 0)
                    {
                        MapperSettingAttribute attr = cusAttrs[0] as MapperSettingAttribute;
                        if (attr != null)
                        {
                            if (attr.Ignore)
                            {
                                continue;
                            }
                            if (!string.IsNullOrEmpty(attr.BindField))
                            {
                                realName = attr.BindField;
                            }
                        }
                    }
                    var entityPi = entityProperList.FirstOrDefault(p => p.Name == realName);
                    if (entityPi == null)
                    {
                        continue;
                    }

                    //Added by wolf
                    if (entityPi.PropertyType == typeof(string) && pi.PropertyType == typeof(string[]))
                    {
                        continue;
                    }
                    else if (entityPi.PropertyType == typeof(string[]) && pi.PropertyType == typeof(string))
                    {
                        continue;
                    }

                    object value = pi.GetValue(t1, null);
                    if (value == null)
                    {
                        continue;
                    }
                    entityPi.SetValue(t2, value, null);
                }
                catch (Exception)
                {
                    continue;
                }

            }
            return t2;
        }
    }
}
