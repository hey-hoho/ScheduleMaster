using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Text;

namespace Hos.ScheduleMaster.Core.Common
{

    /// <summary>
    /// List pager
    /// by hoho
    /// </summary>
    public class ListPager<TModel>
    {
        public ListPager(int pageIndex, int pageSize)
        {
            this.PageIndex = pageIndex;
            this.PageSize = pageSize;
        }

        /// <summary>
        /// Current page number
        /// </summary>
        public int PageIndex { get; private set; }

        /// <summary>
        /// Number of rows per page
        /// </summary>
        public int PageSize { get; private set; }

        /// <summary>
        /// Number of rows to skip
        /// </summary>
        public int SkipCount
        {
            get
            {
                if (PageIndex < 1)
                {
                    PageIndex = 1;
                }
                if (PageSize < 1)
                {
                    PageSize = 10;
                }
                //A page far behind the last one is empty, and must not overflow
                return (int)Math.Min((PageIndex - 1L) * PageSize, int.MaxValue);
            }
        }

        /// <summary>
        /// Total number of rows
        /// </summary>
        public int Total { get; set; }

        /// <summary>
        /// Rows of the current page
        /// </summary>
        public IEnumerable<TModel> Rows;

        /// <summary>
        /// Custom filters
        /// </summary>
        internal List<Expression<Func<TModel, bool>>> Filters { get; set; }

        /// <summary>
        /// Add a query condition
        /// </summary>
        /// <param name="filter"></param>
        public void AddFilter(Expression<Func<TModel, bool>> filter)
        {
            if (this.Filters == null)
            {
                this.Filters = new List<Expression<Func<TModel, bool>>>();
            }
            this.Filters.Add(filter);
        }
    }
}
