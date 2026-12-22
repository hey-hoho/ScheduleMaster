using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Text;

namespace Hos.ScheduleMaster.Core
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public class ServiceMapToAttribute : Attribute
    {
        /// <summary>
        /// Service lifetime, Transient by default
        /// </summary>
        public ServiceLifetime Lifetime { get; set; } = ServiceLifetime.Transient;

        /// <summary>
        /// Type to map to
        /// </summary>
        public Type ServiceType { get; set; }

        /// <summary>
        /// The constructor requires the type to be specified
        /// </summary>
        /// <param name="serviceType"></param>
        public ServiceMapToAttribute(Type serviceType)
        {
            ServiceType = serviceType;
        }
    }
}
