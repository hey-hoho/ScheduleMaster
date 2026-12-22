/*
 * Cron expression builder (Quartz format: second minute hour day month week [year])
 * Usage: hos.cron.bind('#CronExpression', { builder: '#btn_cron_builder', preview: '#cron_preview', startDate: '#StartDate' });
 */
(function ($, window) {
    'use strict';

    var FIELDS = [
        { key: 'second', name: '秒', min: 0, max: 59 },
        { key: 'minute', name: '分钟', min: 0, max: 59 },
        { key: 'hour', name: '小时', min: 0, max: 23 },
        { key: 'day', name: '日', min: 1, max: 31 },
        { key: 'month', name: '月', min: 1, max: 12 },
        { key: 'week', name: '周', min: 1, max: 7 },
        { key: 'year', name: '年', min: 2000, max: 2099 }
    ];
    var WEEK_NAMES = ['', '周日', '周一', '周二', '周三', '周四', '周五', '周六'];
    var WEEK_ALIAS = { SUN: 1, MON: 2, TUE: 3, WED: 4, THU: 5, FRI: 6, SAT: 7 };
    var MONTH_ALIAS = { JAN: 1, FEB: 2, MAR: 3, APR: 4, MAY: 5, JUN: 6, JUL: 7, AUG: 8, SEP: 9, OCT: 10, NOV: 11, DEC: 12 };
    var PRESETS = [
        ['每5秒', '0/5 * * * * ?'],
        ['每分钟', '0 * * * * ?'],
        ['每5分钟', '0 0/5 * * * ?'],
        ['每小时整点', '0 0 * * * ?'],
        ['每天0点', '0 0 0 * * ?'],
        ['每天9点', '0 0 9 * * ?'],
        ['工作日9点', '0 0 9 ? * 2-6'],
        ['每周一9点', '0 0 9 ? * 2'],
        ['每月1号0点', '0 0 0 1 * ?'],
        ['每月最后一天23点', '0 0 23 L * ?']
    ];

    function numInput(role, min, max, value) {
        return '<input type="number" class="cron-num" data-role="' + role + '" min="' + min + '" max="' + max + '" value="' + value + '">';
    }

    function radio(field, mode, html) {
        return '<div class="radio"><label><input type="radio" name="cron-' + field.key + '" value="' + mode + '"><span class="text">' + html + '</span></label></div>';
    }

    function valueLabel(field, v) {
        return field.key === 'week' ? WEEK_NAMES[v] : (v < 10 && field.key !== 'year' ? '0' + v : '' + v);
    }

    function renderField(field) {
        var f = field, unit = f.name, html = '';
        if (f.key === 'year') {
            html += radio(f, 'none', '不指定');
            html += radio(f, 'every', '每年');
            html += radio(f, 'range', '周期 从 ' + numInput('range-from', f.min, f.max, new Date().getFullYear()) + ' 到 ' + numInput('range-to', f.min, f.max, new Date().getFullYear() + 1) + ' 年');
            return html;
        }
        html += radio(f, 'every', '每' + unit + (f.key === 'week' ? '（每天）' : ''));
        if (f.key === 'day' || f.key === 'week') {
            html += radio(f, 'none', '不指定（日和周只能指定其中一个）');
        }
        if (f.key === 'week') {
            html += radio(f, 'range', '周期 从 ' + weekSelect('range-from', 2) + ' 到 ' + weekSelect('range-to', 6));
            html += radio(f, 'nth', '第 ' + numInput('nth-n', 1, 5, 1) + ' 周的 ' + weekSelect('nth-w', 2));
            html += radio(f, 'last', '本月最后一个 ' + weekSelect('last-w', 6));
        } else {
            html += radio(f, 'range', '周期 从 ' + numInput('range-from', f.min, f.max, f.min) + ' 到 ' + numInput('range-to', f.min, f.max, f.min + 1) + ' ' + unit);
            html += radio(f, 'interval', '从 ' + numInput('interval-start', f.min, f.max, f.min) + ' ' + unit + '开始，每 ' + numInput('interval-step', 1, f.max, 1) + ' ' + unit + '执行一次');
        }
        if (f.key === 'day') {
            html += radio(f, 'workday', '每月 ' + numInput('workday-n', 1, 31, 1) + ' 号最近的工作日');
            html += radio(f, 'lastday', '每月最后一天');
        }
        html += radio(f, 'specific', '指定');
        html += '<div class="cron-values">';
        for (var v = f.min; v <= f.max; v++) {
            html += '<label class="cron-value"><input type="checkbox" class="colored-blue" value="' + v + '"><span class="text">' + valueLabel(f, v) + '</span></label>';
        }
        html += '</div>';
        return html;
    }

    function weekSelect(role, value) {
        var html = '<select class="cron-num" data-role="' + role + '">';
        for (var i = 1; i <= 7; i++) {
            html += '<option value="' + i + '"' + (i === value ? ' selected' : '') + '>' + WEEK_NAMES[i] + '</option>';
        }
        return html + '</select>';
    }

    var $modal = null;
    var currentTarget = null;
    var currentOptions = null;

    function ensureModal() {
        if ($modal) return $modal;
        var tabs = '', panes = '';
        $.each(FIELDS, function (i, f) {
            tabs += '<li' + (i === 0 ? ' class="active"' : '') + '><a href="#cron-tab-' + f.key + '" data-toggle="tab">' + f.name + '</a></li>';
            panes += '<div class="tab-pane' + (i === 0 ? ' active' : '') + '" id="cron-tab-' + f.key + '" data-field="' + f.key + '">' + renderField(f) + '</div>';
        });
        var presets = '<select class="form-control input-sm" id="cron-preset"><option value="">常用表达式…</option>';
        $.each(PRESETS, function (i, p) { presets += '<option value="' + p[1] + '">' + p[0] + '（' + p[1] + '）</option>'; });
        presets += '</select>';
        var html =
            '<div class="modal fade" id="cronModal" tabindex="-1" role="dialog"><div class="modal-dialog modal-lg" role="document"><div class="modal-content">' +
            '<div class="modal-header"><button type="button" class="close" data-dismiss="modal">&times;</button><h4 class="modal-title">Cron表达式生成器</h4></div>' +
            '<div class="modal-body">' +
            '<div class="row margin-bottom-10"><div class="col-sm-5">' + presets + '</div></div>' +
            '<ul class="nav nav-tabs">' + tabs + '</ul><div class="tab-content cron-panes">' + panes + '</div>' +
            '<div class="form-group margin-top-10"><label>表达式</label><input type="text" class="form-control" id="cron-result" placeholder="也可以直接输入表达式，生成器会自动解析"></div>' +
            '<p class="cron-warning text-warning" id="cron-warning"></p>' +
            '<div><label>最近5次运行时间</label><ul class="cron-preview-list" id="cron-preview-list"></ul></div>' +
            '</div>' +
            '<div class="modal-footer"><button type="button" class="btn btn-default" data-dismiss="modal">取消</button> <button type="button" class="btn btn-primary" id="cron-ok">确定</button></div>' +
            '</div></div></div>';
        $modal = $(html).appendTo('body');
        $('<style>' +
            '#cronModal .cron-panes{border:1px solid #ddd;border-top:0;padding:10px 15px;min-height:260px}' +
            '#cronModal .radio{margin:4px 0}' +
            '#cronModal .cron-num{width:64px;height:24px;padding:0 4px;margin:0 2px;border:1px solid #ccc}' +
            '#cronModal select.cron-num{width:72px}' +
            '#cronModal .cron-values{padding-left:22px}' +
            '#cronModal .cron-value{display:inline-block;width:56px;margin:2px 0;font-weight:normal}' +
            '#cronModal .cron-preview-list{padding-left:20px;margin:0}' +
            '.cron-preview{margin-left:12px}' +
            '</style>').appendTo('head');

        //Regenerate the expression on any input change
        $modal.on('change input', '.tab-pane input, .tab-pane select', function () {
            var $pane = $(this).closest('.tab-pane');
            var key = $pane.data('field');
            if (this.type !== 'radio') {
                //When a value inside an option changes, select that option automatically
                var $target = $(this).is('.cron-value input') ? $pane.find('input[type=radio][value=specific]') : $(this).closest('.radio').find('input[type=radio]');
                $target.prop('checked', true);
            }
            delete raws[key];
            exclusiveDayWeek(key);
            updateResult();
        });
        $modal.on('input', '#cron-result', function () {
            parseExpression($(this).val(), true);
            preview($(this).val());
        });
        $modal.on('change', '#cron-preset', function () {
            if (this.value) {
                parseExpression(this.value);
                updateResult();
            }
        });
        $modal.on('click', '#cron-ok', function () {
            var value = $.trim($('#cron-result').val());
            if (currentTarget) {
                $(currentTarget).val(value).trigger('change');
            }
            $modal.modal('hide');
        });
        return $modal;
    }

    //Keep the original value for fields the builder cannot show
    var raws = {};

    function paneOf(key) { return $modal.find('#cron-tab-' + key); }

    function exclusiveDayWeek(changedKey) {
        if (changedKey !== 'day' && changedKey !== 'week') return;
        var other = changedKey === 'day' ? 'week' : 'day';
        var mode = paneOf(changedKey).find('input[type=radio]:checked').val();
        var $other = paneOf(other);
        if (mode && mode !== 'none') {
            $other.find('input[type=radio][value=none]').prop('checked', true);
            delete raws[other];
        } else if ($other.find('input[type=radio]:checked').val() === 'none') {
            $other.find('input[type=radio][value=every]').prop('checked', true);
        }
    }

    function intVal($pane, role, field) {
        var v = parseInt($pane.find('[data-role=' + role + ']').val(), 10);
        if (isNaN(v)) v = field.min;
        return v;
    }

    function fieldValue(field) {
        var $pane = paneOf(field.key);
        var mode = $pane.find('input[type=radio]:checked').val();
        if (!mode && raws[field.key] !== undefined) return raws[field.key];
        switch (mode) {
            case 'none': return field.key === 'year' ? '' : '?';
            case 'range': return intVal($pane, 'range-from', field) + '-' + intVal($pane, 'range-to', field);
            case 'interval': return intVal($pane, 'interval-start', field) + '/' + Math.max(1, intVal($pane, 'interval-step', field));
            case 'workday': return intVal($pane, 'workday-n', field) + 'W';
            case 'lastday': return 'L';
            case 'nth': return intVal($pane, 'nth-w', field) + '#' + intVal($pane, 'nth-n', field);
            case 'last': return intVal($pane, 'last-w', field) + 'L';
            case 'specific':
                var values = $pane.find('.cron-value input:checked').map(function () { return this.value; }).get();
                return values.length ? values.join(',') : '*';
            default: return '*';
        }
    }

    function buildExpression() {
        var parts = $.map(FIELDS, function (f) { return fieldValue(f); });
        if (parts[6] === '') parts.pop();
        return parts.join(' ');
    }

    function updateResult() {
        var expr = buildExpression();
        $('#cron-result').val(expr);
        $('#cron-warning').text('');
        preview(expr);
    }

    function toNumber(text, alias) {
        if (/^\d+$/.test(text)) return parseInt(text, 10);
        var n = alias && alias[text.toUpperCase()];
        return n === undefined ? NaN : n;
    }

    //Parse a field value into the UI; return false if it cannot be parsed
    function parseField(field, text) {
        var $pane = paneOf(field.key);
        var alias = field.key === 'week' ? WEEK_ALIAS : (field.key === 'month' ? MONTH_ALIAS : null);
        var check = function (mode) { $pane.find('input[type=radio][value=' + mode + ']').prop('checked', true); return true; };
        var set = function (role, v) { $pane.find('[data-role=' + role + ']').val(v); };
        var m;
        $pane.find('input[type=radio]').prop('checked', false);
        $pane.find('.cron-value input').prop('checked', false);
        if (text === '*') return check('every');
        if (text === '?' || (field.key === 'year' && text === '')) return check('none');
        if (field.key === 'day' && text === 'L') return check('lastday');
        if (field.key === 'day' && (m = /^(\d+)W$/.exec(text))) { set('workday-n', m[1]); return check('workday'); }
        if (field.key === 'week' && (m = /^(\w+)#(\d)$/.exec(text)) && !isNaN(toNumber(m[1], alias))) { set('nth-w', toNumber(m[1], alias)); set('nth-n', m[2]); return check('nth'); }
        if (field.key === 'week' && (m = /^(\w+)L$/.exec(text)) && !isNaN(toNumber(m[1], alias))) { set('last-w', toNumber(m[1], alias)); return check('last'); }
        if ((m = /^(\w+)-(\w+)$/.exec(text)) && !isNaN(toNumber(m[1], alias)) && !isNaN(toNumber(m[2], alias))) {
            set('range-from', toNumber(m[1], alias)); set('range-to', toNumber(m[2], alias)); return check('range');
        }
        if (field.key !== 'week' && field.key !== 'year' && (m = /^(\d+|\*)\/(\d+)$/.exec(text))) {
            set('interval-start', m[1] === '*' ? field.min : m[1]); set('interval-step', m[2]); return check('interval');
        }
        if (field.key !== 'year' && /^\w+(,\w+)*$/.test(text)) {
            var values = text.split(',').map(function (x) { return toNumber(x, alias); });
            if (values.every(function (v) { return v >= field.min && v <= field.max; })) {
                $.each(values, function (i, v) { $pane.find('.cron-value input[value=' + v + ']').prop('checked', true); });
                return check('specific');
            }
        }
        return false;
    }

    function parseExpression(expr, keepText) {
        raws = {};
        var parts = $.trim(expr || '').split(/\s+/);
        var unsupported = [];
        if (parts.length < 6 || parts.length > 7) {
            if (!keepText) parseExpression('0 * * * * ?');
            return;
        }
        if (parts.length === 6) parts.push('');
        $.each(FIELDS, function (i, f) {
            if (!parseField(f, parts[i])) {
                raws[f.key] = parts[i];
                unsupported.push(f.name);
            }
        });
        if (!keepText) $('#cron-result').val($.trim(parts.join(' ')));
        $('#cron-warning').text(unsupported.length ? '字段【' + unsupported.join('、') + '】无法在生成器中展示，已保留原值' : '');
    }

    var previewTimer = null;
    var previewSeq = 0;

    //Ask the server to compute the next run times, callback(success, message, times)
    function fetchPreview(expr, startDate, callback) {
        var seq = ++previewSeq;
        $.getJSON('/Schedule/CronPreview', { expression: expr, startDate: startDate || '' }, function (result) {
            if (seq !== previewSeq) return;
            callback(result.Success, result.Message, result.Data || []);
        }).fail(function () {
            if (seq === previewSeq) callback(false, '预览失败', []);
        });
    }

    function startDateValue() {
        return currentOptions && currentOptions.startDate ? $.trim($(currentOptions.startDate).val()) : '';
    }

    function preview(expr) {
        clearTimeout(previewTimer);
        var $list = $('#cron-preview-list');
        previewTimer = setTimeout(function () {
            fetchPreview(expr, startDateValue(), function (success, message, times) {
                $list.html(success
                    ? $.map(times, function (t) { return '<li>' + t + '</li>'; }).join('')
                    : '<li class="text-danger">' + $('<div>').text(message).html() + '</li>');
            });
        }, 300);
    }

    function bind(input, options) {
        options = options || {};
        var $input = $(input);
        var $preview = $(options.preview);
        var timer = null;
        var refresh = function () {
            clearTimeout(timer);
            var expr = $.trim($input.val());
            if (!expr) { $preview.html(''); return; }
            timer = setTimeout(function () {
                currentOptions = options;
                fetchPreview(expr, startDateValue(), function (success, message, times) {
                    $preview.html(success
                        ? '<span class="text-muted">最近运行：' + times.slice(0, 3).join('，') + (times.length > 3 ? ' …' : '') + '</span>'
                        : '<span class="text-danger">' + $('<div>').text(message).html() + '</span>');
                });
            }, 400);
        };
        $input.on('input change', refresh);
        if (options.startDate) $(options.startDate).on('change', refresh);
        $(options.builder).on('click', function () {
            currentTarget = $input[0];
            currentOptions = options;
            ensureModal();
            $('#cron-preset').val('');
            var expr = $.trim($input.val()) || '0 * * * * ?';
            parseExpression(expr);
            $('#cron-result').val(expr);
            preview(expr);
            $modal.modal('show');
        });
        refresh();
        return { refresh: refresh };
    }

    window.hos = window.hos || {};
    window.hos.cron = { bind: bind, parse: parseExpression, build: buildExpression };
})(jQuery, window);
