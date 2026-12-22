(function ($) {
    var hos = window.hos = window.hos || {};

    var Control = function () { }

    Control.prototype.gridView = function (target, options) {
        var defaults = {
            dataType: "json",
            toolbar: null, //Container for the toolbar buttons
            striped: true,//Whether to show striped rows
            singleSelect: false,
            pagination: true, //Paging
            queryParamsType:"",
            //pageNumber: 1, //Initial page to load, defaults to the first page
            pageSize: 20, //Rows per page (*)
            pageList: [10, 20, 50,100], //Selectable rows per page (*)
            search: false, //Show the search box
            //smartDisplay: false,
            queryParams: function (params) {
                $("#serch-form .form-control")
                    .each(function (index, item) {
                        params[item.id] = item.value;
                    });
                return params;
            },
            sidePagination: "server"
        }
        $.extend(defaults, options);
        var grid = $('#' + target).bootstrapTable(defaults);
        grid.reload = function (params) {
            this.bootstrapTable("refresh", params);
        }
        grid.getData = function (rowIndex) {
            var data = this.bootstrapTable("getData");
            if (typeof(rowIndex)=='number' && rowIndex > -1) {
                return data[rowIndex];
            }
            return data;
        }
        return grid;
    }

    hos.ui = hos.ui || {};
    $.extend(hos.ui, {
        ctrl: new Control()
    });
})(jQuery);

