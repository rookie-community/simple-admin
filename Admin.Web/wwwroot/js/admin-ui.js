/* ==========================================================================
   后台列表页公共交互（window.AdminUI）
   --------------------------------------------------------------------------
   与 simple-web-admin 保持同一套范式：
     1. 所有 AJAX 接口统一返回 layui 的 { code, msg, count, data } 结构，
        code === 0 为成功，失败时 msg 直接提示给用户；
     2. 新增 / 编辑 / 查看 / 权限等弹层一律用 layer.open({ type: 2 }) 打开
        「独立页面」，弹层的按钮条（保存 / 取消 / 关闭）由列表页配置，
        子页面只保留一个隐藏的提交按钮，父子交互全部收敛在这里。

   用法：在 layui.js 之后、layui.use(...) 之前引入本文件，
        layui.use([...], function () { AdminUI.post(url, data, done); ... });
   ========================================================================== */
(function (global) {
    'use strict';

    function pad(value) {
        return value < 10 ? '0' + value : '' + value;
    }

    /* ------------------------------ 通用格式化 ------------------------------ */

    function escapeHtml(value) {
        return String(value === null || value === undefined ? '' : value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    /* 列表里的日期只到分钟 */
    function formatDate(value) {
        var date = toDate(value);
        if (!date) {
            return '—';
        }

        return date.getFullYear() + '-' + pad(date.getMonth() + 1) + '-' + pad(date.getDate())
            + ' ' + pad(date.getHours()) + ':' + pad(date.getMinutes());
    }

    function formatDateTime(value) {
        var date = toDate(value);
        if (!date) {
            return '—';
        }

        return date.getFullYear() + '-' + pad(date.getMonth() + 1) + '-' + pad(date.getDate())
            + ' ' + pad(date.getHours()) + ':' + pad(date.getMinutes()) + ':' + pad(date.getSeconds());
    }

    function toDate(value) {
        if (!value) {
            return null;
        }

        var date = new Date(value);
        return isNaN(date.getTime()) ? null : date;
    }

    /* 耗时（毫秒） */
    function formatDuration(value) {
        if (value === null || value === undefined || value === '') {
            return '—';
        }

        if (value < 1000) {
            return value + ' ms';
        }

        return (value / 1000).toFixed(2) + ' s';
    }

    /* 主键为 Guid，列表里只展示前 8 位，完整值放在 title 上 */
    function shortId(value) {
        var text = value === null || value === undefined ? '' : String(value);
        return '<span title="' + escapeHtml(text) + '">' + escapeHtml(text.substring(0, 8)) + '</span>';
    }

    /* 服务端可能把结果包在 result 里（部分框架约定），这里统一剥一层 */
    function unwrap(res) {
        return res && res.result !== undefined ? res.result : res;
    }

    /* ------------------------------ 请求封装 ------------------------------ */

    /* 统一 POST：成功回调只在 code === 0 时执行，失败与网络异常都由本函数提示 */
    function post(url, payload, onSuccess, options) {
        var $ = layui.$;
        var layer = layui.layer;
        var settings = options || {};
        var loading = layer.load(2, { shade: 0.1 });

        return $.ajax({
            url: url,
            type: 'POST',
            data: payload,
            dataType: 'json',
            // 数组参数展开成 ids=a&ids=b，服务端才能绑定到集合；标量参数不受影响
            traditional: true
        }).done(function (res) {
            var result = unwrap(res) || {};

            if (result.code === 0) {
                layer.msg(result.msg || '操作成功', { offset: '15px', icon: 1, time: 1000 }, function () {
                    if (onSuccess) {
                        onSuccess(result);
                    }
                });
            } else {
                layer.msg(result.msg || '操作失败', { offset: '15px', icon: 2, time: 2000 });
            }
        }).fail(function () {
            layer.msg(settings.errorMessage || '网络异常，请稍后重试', { offset: '15px', icon: 2, time: 2000 });
        }).always(function () {
            layer.close(loading);
        });
    }

    /* 删除类操作统一先确认再提交 */
    function confirm(text, onOk, title) {
        layui.layer.confirm(text, { icon: 3, title: title || '提示' }, function (index) {
            layui.layer.close(index);
            onOk();
        });
    }

    /* layui 的 'full-N' 表示「视口高度 - N」，N 取表格顶部到视口顶部的距离加底部留白 45
       （卡片内边距 15 + 卡片外边距 15 + 页面内边距 15） */
    function fullHeightGap($elem) {
        return Math.ceil($elem.offset().top) + 45;
    }

    /* ------------------------------ 弹层（父子交互） ------------------------------ */

    /* 以 iframe 打开独立表单页：layer 渲染「保存 / 取消」按钮条，点保存时触发子页面
       隐藏的提交按钮，先走子页面的校验，再回父页面提交 */
    function openFormLayer(options) {
        var opts = options || {};

        layui.layer.open({
            type: 2,
            title: opts.title || '编辑',
            content: opts.url,
            area: opts.area || ['620px', '420px'],
            maxmin: !!opts.maxmin,
            shadeClose: false,
            btn: opts.buttons || ['保存', '取消'],
            yes: function (index, layero) {
                submitFormLayer(index, layero, opts);
                return false;
            }
        });
    }

    /* 取弹层里的子页面 window：layer 给 iframe 的 name / id 约定为 layui-layer-iframe + index，
       同名 iframe 会挂到 window 上；个别浏览器/场景下拿不到时退回直接取 iframe 元素 */
    function resolveChildWindow(index, layero) {
        var child = global['layui-layer-iframe' + index];

        if (child && child.document && child.layui) {
            return child;
        }

        var iframe = layero && layero.find ? layero.find('iframe')[0] : null;

        return iframe ? iframe.contentWindow : null;
    }

    /* 父页面点「保存」时：把子页面表单序列化后提交到子页面声明的 action，
       失败时保持弹层打开，便于用户继续修改。
       子页面是独立文档，可能比弹层晚一点完成加载，因此这里带几次重试。 */
    function submitFormLayer(index, layero, options) {
        var opts = options || {};
        var attempts = 0;

        function run() {
            var child = resolveChildWindow(index, layero);

            if (!child || !child.layui || !child.layui.form) {
                retry();
                return;
            }

            // 用子页面的 jQuery 操作子页面的 DOM，避免跨文档取值带来的差异
            var child$ = child.layui.$;
            var childForm = child$('form').first();
            var childSubmit = childForm.find('[lay-submit]');

            if (!childForm.length || !childSubmit.length) {
                retry();
                return;
            }

            // 只绑定一次，避免重复点击「保存」时注册多个处理函数
            if (!child.adminFormSubmitBound) {
                child.adminFormSubmitBound = true;

                child.layui.form.on('submit(' + childSubmit.attr('lay-filter') + ')', function () {
                    post(childForm.attr('action'), childForm.serialize(), function () {
                        layui.layer.close(index);

                        if (opts.onSaved) {
                            opts.onSaved();
                        }
                    });
                });
            }

            childSubmit.trigger('click');
        }

        function retry() {
            attempts += 1;

            if (attempts > 12) {
                layui.layer.msg('表单尚未加载完成，请稍后重试', { offset: '15px', icon: 2 });
                return;
            }

            setTimeout(run, 120);
        }

        run();
    }

    /* 以 iframe 打开只读页面（查看详情）：按钮条同样由列表页配置，默认只有一个「关闭」 */
    function openViewLayer(options) {
        var opts = options || {};

        layui.layer.open({
            type: 2,
            title: opts.title || '查看',
            content: opts.url,
            area: opts.area || ['760px', '560px'],
            maxmin: !!opts.maxmin,
            shadeClose: true,
            btn: opts.buttons || ['关闭'],
            yes: function (index) {
                layui.layer.close(index);
                return false;
            }
        });
    }

    /* 弹层内的下拉/表格等控件在 iframe 里初始化的辅助：等待 iframe 加载完成 */
    function onLayerReady(index, callback) {
        var iframeWindow = global['layui-layer-iframe' + index];

        if (!iframeWindow) {
            return;
        }

        if (iframeWindow.document.readyState === 'complete') {
            callback(iframeWindow);
        } else {
            iframeWindow.addEventListener('load', function () {
                callback(iframeWindow);
            });
        }
    }

    global.AdminUI = {
        pad: pad,
        escapeHtml: escapeHtml,
        formatDate: formatDate,
        formatDateTime: formatDateTime,
        formatDuration: formatDuration,
        shortId: shortId,
        unwrap: unwrap,
        post: post,
        confirm: confirm,
        fullHeightGap: fullHeightGap,
        openFormLayer: openFormLayer,
        submitFormLayer: submitFormLayer,
        openViewLayer: openViewLayer,
        onLayerReady: onLayerReady
    };
})(window);
