<%@ Page Title="" Language="C#" MasterPageFile="~/Site.Master" AutoEventWireup="true" %>
<asp:Content ID="Content1" ContentPlaceHolderID="HeadContent" runat="server">
    <style type="text/css">
        .configTable { border-collapse: collapse; margin: 15px 0; width: 700px; }
        .configTable td { border-bottom: 1px solid #C4C4C4; padding: 8px 10px; }
        .configTable td.check { width: 30px; text-align: center; }
        .configTable .key { color: #888888; font-size: 11px; }
        #configMsg { min-height: 20px; font-weight: bold; }
        #configMsg.ok { color: #006600; }
        #configMsg.error { color: #CC0000; }
        .configTable td.label { width: 330px; }
        .configTable input.num { width: 70px; text-align: right; }
        .configTable .hint { color: #666666; font-size: 11px; }
        h3.configHead { margin: 25px 0 0 0; }
        .configMsg { min-height: 18px; font-weight: bold; }
        .configMsg.ok { color: #006600; }
        .configMsg.error { color: #CC0000; }
    </style>
</asp:Content>
<asp:Content ID="Content2" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Cấu hình trò chơi</h2>
    <p>Bật hoặc tắt từng tùy chọn. Thay đổi được lưu ngay và áp dụng cho máy chủ đang chạy.</p>
    <table class="configTable">
        <tr>
            <td class="check"><input type="checkbox" id="CardResetAlwaysMax" class="gameOption" disabled="disabled" /></td>
            <td><label for="CardResetAlwaysMax">Tẩy điểm thẻ bài luôn ra chỉ số cao nhất</label><br /><span class="key">CardResetAlwaysMax</span></td>
        </tr>
        <tr>
            <td class="check"><input type="checkbox" id="TexpNoDailyLimit" class="gameOption" disabled="disabled" /></td>
            <td><label for="TexpNoDailyLimit">Tu luyện không giới hạn số lần mỗi ngày</label><br /><span class="key">TexpNoDailyLimit</span></td>
        </tr>
        <tr>
            <td class="check"><input type="checkbox" id="ItemAdvanceAlwaysSucceed" class="gameOption" disabled="disabled" /></td>
            <td><label for="ItemAdvanceAlwaysSucceed">Tăng bậc vật phẩm bằng Đá tăng bậc luôn thành công</label><br /><span class="key">ItemAdvanceAlwaysSucceed</span></td>
        </tr>
        <tr>
            <td class="check"><input type="checkbox" id="WishBeadAlwaysSucceed" class="gameOption" disabled="disabled" /></td>
            <td><label for="WishBeadAlwaysSucceed">Dát vàng bằng Châu báu chúc phúc luôn thành công</label><br /><span class="key">WishBeadAlwaysSucceed</span></td>
        </tr>
        <tr>
            <td class="check"><input type="checkbox" id="StrengthenAlwaysSucceed" class="gameOption" disabled="disabled" /></td>
            <td><label for="StrengthenAlwaysSucceed">Cường hóa luôn thành công</label><br /><span class="key">StrengthenAlwaysSucceed</span></td>
        </tr>
        <tr>
            <td class="check"><input type="checkbox" id="FreeMatchCountsAsGuildWar" class="gameOption" disabled="disabled" /></td>
            <td><label for="FreeMatchCountsAsGuildWar">Mọi trận đấu tự do (kể cả chơi một mình) đều được tính là chiến hội cho nhiệm vụ và nhiệm vụ hội</label><br /><span class="key">FreeMatchCountsAsGuildWar</span></td>
        </tr>
        <tr>
            <td class="check"><input type="checkbox" id="SkipCheckCode" class="gameOption" disabled="disabled" /></td>
            <td><label for="SkipCheckCode">Không hiện mã xác nhận chống bot (chọn số) trong game</label><br /><span class="key">SkipCheckCode</span></td>
        </tr>
        <tr>
            <td class="check"><input type="checkbox" id="BotMatchIgnoreAimTime" class="gameOption" disabled="disabled" /></td>
            <td><label for="BotMatchIgnoreAimTime">Đấu với bot: thời gian ngắm không làm chậm lượt kế tiếp</label><br /><span class="key">BotMatchIgnoreAimTime</span></td>
        </tr>
    </table>
    <div id="configMsg"></div>

    <h3 class="configHead">Tỉ lệ nhận thưởng</h3>
    <p class="hint">Nhân với phần thưởng bình thường, áp dụng mọi lúc cho mọi máy chủ game (1 = bình thường, 2 = gấp đôi). Lưu sẽ thay thế các sự kiện nhân đôi đang có của loại đó.</p>
    <table class="configTable">
        <tr><td class="label"><label for="rate0">Kinh nghiệm (EXP)</label></td>
            <td>x <input type="number" id="rate0" class="num rate" data-type="0" min="0.1" max="100" step="0.1" disabled="disabled" /> <button type="button" class="saveRate" data-type="0">Lưu</button></td></tr>
        <tr><td class="label"><label for="rate1">Vàng</label></td>
            <td>x <input type="number" id="rate1" class="num rate" data-type="1" min="0.1" max="100" step="0.1" disabled="disabled" /> <button type="button" class="saveRate" data-type="1">Lưu</button></td></tr>
        <tr><td class="label"><label for="rate2">Cống hiến hội</label></td>
            <td>x <input type="number" id="rate2" class="num rate" data-type="2" min="0.1" max="100" step="0.1" disabled="disabled" /> <button type="button" class="saveRate" data-type="2">Lưu</button></td></tr>
    </table>
    <div id="rateMsg" class="configMsg"></div>

    <h3 class="configHead">Cường hóa và vật phẩm hiếm</h3>
    <table class="configTable">
        <tr><td class="label"><label for="StrengthenRatePercent">Tỉ lệ cường hóa thành công</label><br /><span class="key">StrengthenRatePercent</span></td>
            <td><input type="number" id="StrengthenRatePercent" class="num numberOption" min="1" max="10000" step="10" disabled="disabled" /> % <button type="button" class="saveNumber" data-name="StrengthenRatePercent">Lưu</button><br />
                <span class="hint">% của tỉ lệ gốc: 100 = bình thường, 200 = gấp đôi. Không có tác dụng khi bật "Cường hóa luôn thành công" ở trên.</span></td></tr>
        <tr><td class="label"><label for="DropLuckPercent">May mắn khi mở rương và nhặt đồ trong trận</label><br /><span class="key">DropLuckPercent</span></td>
            <td><input type="number" id="DropLuckPercent" class="num numberOption" min="0" max="100" step="10" disabled="disabled" /> % <button type="button" class="saveNumber" data-name="DropLuckPercent">Lưu</button><br />
                <span class="hint">0 = bình thường, 100 = mọi vật phẩm trong rương hoặc danh sách rơi đều có cơ hội như nhau (vật phẩm hiếm ra thường hơn).</span></td></tr>
    </table>
    <div id="numberMsg" class="configMsg"></div>

    <h3 class="configHead">VIP cho nhân vật</h3>
    <p class="hint">Tên tài khoản, tên nhân vật hoặc ID. Nếu nhân vật đang online, họ sẽ bị cho thoát game vài giây để cập nhật.</p>
    <table class="configTable">
        <tr><td class="label"><label for="vipUser">Nhân vật</label></td>
            <td><input type="text" id="vipUser" /> <button type="button" id="vipFind">Xem VIP hiện tại</button> <span id="vipNow" class="hint"></span></td></tr>
        <tr><td class="label"><label for="vipLevel">Cấp VIP</label></td>
            <td><select id="vipLevel">
                    <option value="0">0 (bỏ VIP)</option><option value="1">1</option><option value="2">2</option><option value="3">3</option>
                    <option value="4">4</option><option value="5">5</option><option value="6">6</option><option value="7">7</option>
                    <option value="8">8</option><option value="9" selected="selected">9</option>
                </select></td></tr>
        <tr><td class="label"><label for="vipDays">Số ngày</label></td>
            <td><input type="number" id="vipDays" class="num" min="1" max="36500" value="365" /> <span class="hint">từ 93 ngày trở lên là VIP vàng</span></td></tr>
        <tr><td></td><td><button type="button" id="vipSave">Đặt VIP</button></td></tr>
    </table>
    <div id="vipMsg" class="configMsg"></div>
    <script type="text/javascript">
        $(function () {
            var $j = jQuery;
            var msg = $j("#configMsg");
            function show(text, ok) {
                msg.text(text).attr("class", ok ? "ok" : "error");
            }
            $j.ajax({
                type: "POST",
                url: "mainRequest.ashx/GetGameOptions",
                data: "{}",
                contentType: "application/json; charset=utf-8",
                dataType: "json",
                success: function (result) {
                    $j.each(result.d, function (name, on) {
                        $j("#" + name).prop("checked", on).prop("disabled", false);
                    });
                },
                error: function () {
                    show("Không tải được cấu hình.", false);
                }
            });
            function call(method, args, done, fail) {
                $j.ajax({
                    type: "POST",
                    url: "mainRequest.ashx/" + method,
                    data: JSON.stringify(args),
                    contentType: "application/json; charset=utf-8",
                    dataType: "json",
                    success: function (result) { done(result.d); },
                    error: function (xhr) {
                        var text = "Lỗi máy chủ.";
                        try { text = JSON.parse(xhr.responseText).Message || text; } catch (e) { }
                        fail(text);
                    }
                });
            }
            function say(box, text, ok) {
                $j(box).text(text).attr("class", "configMsg " + (ok ? "ok" : "error"));
            }
            function saved(box, d) {
                if (!d.Saved) {
                    say(box, d.Error || "Lưu thất bại!", false);
                } else if (d.Reloaded) {
                    say(box, "Đã lưu và áp dụng cho máy chủ.", true);
                } else {
                    say(box, "Đã lưu. Không kết nối được máy chủ trung tâm: thay đổi sẽ áp dụng khi khởi động lại máy chủ game.", true);
                }
            }

            call("GetRates", {}, function (d) {
                $j("#rate0").val(d.Exp); $j("#rate1").val(d.Gold); $j("#rate2").val(d.Offer);
                $j(".rate").prop("disabled", false);
            }, function (text) { say("#rateMsg", "Không tải được tỉ lệ: " + text, false); });
            $j(".saveRate").click(function () {
                var button = $j(this), type = parseInt(button.data("type"), 10);
                var rate = parseFloat($j("#rate" + type).val());
                if (isNaN(rate)) { say("#rateMsg", "Hãy nhập một số.", false); return; }
                button.prop("disabled", true);
                call("SetRate", { Type: type, Rate: rate }, function (d) { saved("#rateMsg", d); button.prop("disabled", false); },
                    function (text) { say("#rateMsg", text, false); button.prop("disabled", false); });
            });

            call("GetNumberOptions", {}, function (d) {
                $j.each(d, function (name, value) { $j("#" + name).val(value).prop("disabled", false); });
            }, function (text) { say("#numberMsg", "Không tải được cấu hình: " + text, false); });
            $j(".saveNumber").click(function () {
                var button = $j(this), name = button.data("name");
                var value = parseInt($j("#" + name).val(), 10);
                if (isNaN(value)) { say("#numberMsg", "Hãy nhập một số nguyên.", false); return; }
                button.prop("disabled", true);
                call("SetNumberOption", { Name: name, Value: value }, function (d) { saved("#numberMsg", d); button.prop("disabled", false); },
                    function (text) { say("#numberMsg", text, false); button.prop("disabled", false); });
            });

            $j("#vipFind").click(function () {
                var user = $j.trim($j("#vipUser").val());
                if (!user) { say("#vipMsg", "Hãy nhập tên nhân vật.", false); return; }
                call("GetVip", { UserName: user }, function (d) {
                    if (!d.Found) { $j("#vipNow").text(""); say("#vipMsg", d.Error, false); return; }
                    $j("#vipNow").text(d.NickName + ": " + (d.Level > 0 ? "VIP " + d.Level + " đến " + d.Expire : "chưa có VIP"));
                    say("#vipMsg", "", true);
                }, function (text) { say("#vipMsg", text, false); });
            });
            $j("#vipSave").click(function () {
                var user = $j.trim($j("#vipUser").val());
                var level = parseInt($j("#vipLevel").val(), 10), days = parseInt($j("#vipDays").val(), 10);
                if (!user) { say("#vipMsg", "Hãy nhập tên nhân vật.", false); return; }
                if (level > 0 && isNaN(days)) { say("#vipMsg", "Hãy nhập số ngày.", false); return; }
                var button = $j(this).prop("disabled", true);
                say("#vipMsg", "Đang cập nhật... (có thể mất vài giây nếu nhân vật đang online)", true);
                call("SetVip", { UserName: user, Level: level, Days: isNaN(days) ? 0 : days }, function (d) {
                    say("#vipMsg", d.Message, d.Saved);
                    button.prop("disabled", false);
                    if (d.Saved) { $j("#vipFind").click(); }
                }, function (text) { say("#vipMsg", text, false); button.prop("disabled", false); });
            });

            $j(".gameOption").change(function () {
                var box = $j(this);
                var on = box.is(":checked");
                box.prop("disabled", true);
                $j.ajax({
                    type: "POST",
                    url: "mainRequest.ashx/SetGameOption",
                    data: JSON.stringify({ Name: box.attr("id"), Value: on }),
                    contentType: "application/json; charset=utf-8",
                    dataType: "json",
                    success: function (result) {
                        if (!result.d.Saved) {
                            box.prop("checked", !on);
                            show("Lưu thất bại!", false);
                        } else if (result.d.Reloaded) {
                            show("Đã lưu và áp dụng cho máy chủ.", true);
                        } else {
                            show("Đã lưu. Không kết nối được máy chủ trung tâm: thay đổi sẽ áp dụng khi khởi động lại máy chủ game.", true);
                        }
                    },
                    error: function () {
                        box.prop("checked", !on);
                        show("Lưu thất bại!", false);
                    },
                    complete: function () {
                        box.prop("disabled", false);
                    }
                });
            });
        });
    </script>
</asp:Content>
