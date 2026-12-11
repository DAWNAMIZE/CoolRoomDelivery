using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ColdRoom.Api;
using ColdRoom.Core;
using ColdRoom.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace ColdRoom.App.Screens
{
    public sealed class OrdersScreen : ScreenView
    {
        public override string Route => "orders";
        public override string NavLabel => "Orders";
        public override string Badge => "OR";
        public override string Eyebrow => "Customer \u00B7 Lagos";
        public override string Title => "Orders";
        public override string Subtitle => "Every order moves through one clear pipeline, from placement to receipt.";

        private static readonly string[] Statuses =
        {
            "Placed",
            "Confirmed",
            "Packed",
            "AssignedToRider",
            "InTransit",
            "ArrivedAtPickup",
            "Received"
        };

        private readonly List<Order> _orders = new();
        private readonly List<PickupStation> _stations = new();
        private readonly Dictionary<string, string> _receiptCodes = new();
        private readonly Dictionary<string, string> _receiptErrors = new();
        private readonly Dictionary<string, Label> _receiptErrorLabels = new();

        private VisualElement _ordersHost;
        private Label _countPill;
        private Label _syncedNote;
        private string _loadError;
        private bool _loaded;
        private string _cancellingId;
        private string _confirmingId;
        private int _requestId;

        protected override void Build(VisualElement root)
        {
            root.Add(PageHead());

            var section = Ui.Col("section");
            var countPill = Ui.Pill("Loading\u2026", "pill-soft");
            _countPill = countPill.Q<Label>();
            _syncedNote = Ui.Text("Loading orders\u2026", "section-note");
            section.Add(Ui.SectionHead("Your orders", "Order history", countPill));

            _ordersHost = Ui.Col("orders-host");
            _ordersHost.Add(LoadingState("Loading your orders\u2026"));
            section.Add(_ordersHost);

            var footer = Ui.Row("orders-footer");
            footer.Add(_syncedNote);
            footer.Add(Ui.Spacer());
            footer.Add(Ui.Ghost("Refresh orders", () => _ = LoadAsync()));
            section.Add(footer);

            root.Add(section);
            root.Add(BuildPipeline());
        }

        public override void OnShow()
        {
            _ = LoadAsync();
        }

        private async Task LoadAsync()
        {
            int request = ++_requestId;
            _loadError = null;

            if (!_loaded)
            {
                _ordersHost.Clear();
                _ordersHost.Add(LoadingState("Loading your orders\u2026"));
                _countPill.text = "Loading\u2026";
                _syncedNote.text = "Loading orders\u2026";
            }

            try
            {
                Task<IReadOnlyList<Order>> ordersTask = Shell.Api.GetOrders();
                Task<IReadOnlyList<PickupStation>> stationsTask = Shell.Api.GetStations();
                await Task.WhenAll(ordersTask, stationsTask);
                if (request != _requestId)
                {
                    return;
                }

                _orders.Clear();
                _orders.AddRange(ordersTask.Result);
                _stations.Clear();
                _stations.AddRange(stationsTask.Result);
                _loaded = true;
                Render();
            }
            catch (ApiException exception)
            {
                if (request == _requestId)
                {
                    _loadError = exception.Message;
                    Render();
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Orders load failed: {exception.Message}");
                if (request == _requestId)
                {
                    _loadError = "Your orders could not be loaded.";
                    Render();
                }
            }
        }

        private void Render()
        {
            _countPill.text = _orders.Count == 1 ? "1 order" : $"{_orders.Count} orders";
            _syncedNote.text = "Lagos time \u00B7 " + LagosTime.Clock + " WAT";

            _receiptErrorLabels.Clear();
            _ordersHost.Clear();

            if (_loadError != null)
            {
                _ordersHost.Add(ErrorState("Orders unavailable", _loadError, () => _ = LoadAsync()));
                return;
            }

            if (_orders.Count == 0)
            {
                _ordersHost.Add(EmptyState(
                    "OR",
                    "No orders yet",
                    "Place an order and track its status here, from the cold room to your pickup station.",
                    ("Start an order", () => Shell.Navigate("shop"))));
                return;
            }

            foreach (Order order in _orders)
            {
                _ordersHost.Add(OrderCard(order));
            }
        }

        private VisualElement OrderCard(Order order)
        {
            var card = Ui.Col("card", "order-card");

            var top = Ui.Row("order-top", "wrap");
            top.Add(Ui.Text(order.PublicCode, "order-code"));
            top.Add(Ui.Pill(order.Status.ToString(), StatusClass(order.Status)));
            top.Add(Ui.Pill(order.Urgency.ToString(), UrgencyClass(order.Urgency)));
            top.Add(Ui.Spacer());
            top.Add(Ui.Text(TimeText.Stamp(order.CreatedAt), "order-time"));
            card.Add(top);

            var items = Ui.Col("order-items");
            if (order.Lines == null || order.Lines.Count == 0)
            {
                items.Add(Ui.Text("No line items recorded.", "order-line-name"));
            }
            else
            {
                foreach (OrderLine line in order.Lines)
                {
                    var row = Ui.Row("order-line");
                    row.Add(Ui.Text(line.Name, "order-line-name"));
                    row.Add(Ui.Text($"{line.Qty} \u00D7 {Money.Format(line.UnitPriceKobo)}", "order-line-qty"));
                    row.Add(Ui.Spacer());
                    row.Add(Ui.Text(Money.Format(line.UnitPriceKobo * line.Qty), "order-line-total"));
                    items.Add(row);
                }
            }

            card.Add(items);

            var foot = Ui.Row("order-foot", "wrap");
            foot.Add(Ui.Field("Pickup station", StationName(order.StationId), "order-field"));
            foot.Add(Ui.Field("Items", ItemCount(order) == 1 ? "1 item" : $"{ItemCount(order)} items", "order-field"));

            var total = Ui.Col("field", "order-field", "order-total-field");
            total.Add(Ui.Text("TOTAL", "field-label"));
            total.Add(Ui.Text(Money.Format(order.TotalKobo), "order-total-value"));
            foot.Add(total);
            foot.Add(Ui.Spacer());

            if (CanCancel(order.Status))
            {
                bool busy = _cancellingId != null;
                var cancel = Ui.Button(
                    _cancellingId == order.Id ? "Cancelling\u2026" : "Cancel order",
                    () => _ = CancelOrderAsync(order),
                    "btn", "btn-secondary", "order-cancel");
                cancel.SetEnabled(!busy);
                foot.Add(cancel);
            }
            else
            {
                foot.Add(Ui.Text(StatusNote(order.Status), "order-status-note"));
            }

            card.Add(foot);

            if (order.Status == OrderStatus.ArrivedAtPickup)
            {
                card.Add(ReceiptPanel(order));
            }

            return card;
        }

        private async Task CancelOrderAsync(Order order)
        {
            if (_cancellingId != null)
            {
                return;
            }

            _cancellingId = order.Id;
            Render();

            try
            {
                Order updated = await Shell.Api.CancelOrder(order.Id);
                int index = _orders.FindIndex(o => o.Id == updated.Id);
                if (index >= 0)
                {
                    _orders[index] = updated;
                }

                Shell.ShowToast($"Order {updated.PublicCode} cancelled");
            }
            catch (ApiException exception)
            {
                Shell.ShowToast(exception.Message);
                await LoadAsync();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Cancel order failed: {exception.Message}");
                Shell.ShowToast("The order could not be cancelled. Try again.");
            }
            finally
            {
                _cancellingId = null;
                Render();
            }
        }

        private static bool CanCancel(OrderStatus status)
        {
            return status == OrderStatus.Placed || status == OrderStatus.Confirmed;
        }

        private VisualElement ReceiptPanel(Order order)
        {
            bool supported = BarcodeScanner.IsSupported;
            bool busy = _confirmingId != null;

            var panel = Ui.Col("confirm-panel");
            panel.Add(Ui.Text("PICKUP CONFIRMATION", "card-kicker"));
            panel.Add(Ui.Text("Confirm receipt", "confirm-title"));
            panel.Add(Ui.Text(
                "Scan the rider's barcode or type the code shown on their screen. Only this order's code is accepted.",
                "confirm-copy"));

            var actions = Ui.Row("confirm-actions", "wrap");
            var scan = Ui.Button(
                supported ? "Scan barcode" : "Scan barcode (WebGL only)",
                () => StartReceiptScan(order),
                "btn", "btn-primary", "confirm-scan");
            scan.SetEnabled(supported && !busy);
            actions.Add(scan);

            var simulate = Ui.Button(
                "Simulate scan",
                () => ValidateReceiptCode(order, BarcodeScanner.PayloadFor(order.Id, order.PublicCode)),
                "btn", "btn-secondary", "confirm-simulate");
            simulate.SetEnabled(!busy);
            actions.Add(simulate);
            panel.Add(actions);

            if (!supported)
            {
                panel.Add(Ui.Text(
                    "Camera scanning needs a WebGL build. Use the code field or Simulate scan in the Editor.",
                    "receipt-note"));
            }

            var manual = Ui.Row("receipt-manual", "wrap");
            var input = new TextField("Receipt code")
            {
                value = _receiptCodes.TryGetValue(order.Id, out string saved) ? saved : string.Empty
            };
            input.AddToClassList("auth-input");
            input.AddToClassList("receipt-input");
            input.textEdition.placeholder = "CR-XXXX or CR|order|CR-XXXX";
            input.SetEnabled(!busy);
            input.RegisterValueChangedCallback(evt =>
            {
                _receiptCodes[order.Id] = evt.newValue ?? string.Empty;
                ClearReceiptError(order.Id);
            });
            input.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    ConfirmTypedCode(order, input);
                    evt.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            manual.Add(input);

            var confirm = Ui.Button(
                _confirmingId == order.Id ? "Confirming\u2026" : "Confirm",
                () => ConfirmTypedCode(order, input),
                "btn", "btn-primary", "receipt-confirm");
            confirm.SetEnabled(!busy);
            manual.Add(confirm);
            panel.Add(manual);

            string error = _receiptErrors.TryGetValue(order.Id, out string message) ? message : string.Empty;
            var errorLabel = Ui.Text(error, "receipt-error");
            errorLabel.style.display = string.IsNullOrEmpty(error) ? DisplayStyle.None : DisplayStyle.Flex;
            _receiptErrorLabels[order.Id] = errorLabel;
            panel.Add(errorLabel);

            if (_confirmingId == order.Id)
            {
                panel.Add(Ui.Text("Checking this code with the order service\u2026", "receipt-note"));
            }

            return panel;
        }

        private void StartReceiptScan(Order order)
        {
            if (_confirmingId != null)
            {
                return;
            }

            ClearReceiptError(order.Id);
            if (!BarcodeScanner.Start(
                    raw => ValidateReceiptCode(order, raw),
                    () => Shell.ShowToast("Scan cancelled. Nothing was confirmed."),
                    message => SetReceiptError(order.Id, message)))
            {
                SetReceiptError(order.Id, BarcodeScanner.UnavailableReason);
            }
        }

        private void ConfirmTypedCode(Order order, TextField input)
        {
            if (_confirmingId != null)
            {
                return;
            }

            _receiptCodes[order.Id] = input.value ?? string.Empty;
            ValidateReceiptCode(order, input.value);
        }

        private void ValidateReceiptCode(Order order, string raw)
        {
            if (_confirmingId != null)
            {
                return;
            }

            string code = (raw ?? string.Empty).Trim();
            if (!IsReceiptCodeFor(order, code))
            {
                SetReceiptError(order.Id,
                    string.IsNullOrEmpty(code)
                        ? "Enter the code shown on the rider's screen."
                        : "That code does not match this order. Check the rider's screen and try again.");
                return;
            }

            _ = ConfirmReceiptAsync(order);
        }

        private static bool IsReceiptCodeFor(Order order, string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return false;
            }

            string trimmed = code.Trim();
            if (string.Equals(trimmed, order.PublicCode, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string payload = BarcodeScanner.PayloadFor(order.Id, order.PublicCode);
            return string.Equals(trimmed, payload, StringComparison.OrdinalIgnoreCase);
        }

        private async Task ConfirmReceiptAsync(Order order)
        {
            if (_confirmingId != null)
            {
                return;
            }

            _confirmingId = order.Id;
            ClearReceiptError(order.Id);
            Render();

            try
            {
                Order updated = await Shell.Api.ConfirmReceipt(order.Id);
                int index = _orders.FindIndex(o => o.Id == updated.Id);
                if (index >= 0)
                {
                    _orders[index] = updated;
                }

                _receiptCodes.Remove(order.Id);
                _receiptErrors.Remove(order.Id);
                Shell.ShowToast($"Order {updated.PublicCode} received");
            }
            catch (ApiException exception)
            {
                Shell.ShowToast(exception.Message);
                _receiptErrors[order.Id] = exception.Message;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Confirm receipt failed: {exception.Message}");
                Shell.ShowToast("The receipt could not be confirmed. Try again.");
            }
            finally
            {
                _confirmingId = null;
                Render();
            }
        }

        private void SetReceiptError(string orderId, string message)
        {
            _receiptErrors[orderId] = string.IsNullOrWhiteSpace(message)
                ? "The receipt could not be confirmed."
                : message;
            if (_receiptErrorLabels.TryGetValue(orderId, out Label label))
            {
                label.text = _receiptErrors[orderId];
                label.style.display = DisplayStyle.Flex;
            }
        }

        private void ClearReceiptError(string orderId)
        {
            _receiptErrors.Remove(orderId);
            if (_receiptErrorLabels.TryGetValue(orderId, out Label label))
            {
                label.text = string.Empty;
                label.style.display = DisplayStyle.None;
            }
        }

        private static string StatusNote(OrderStatus status)
        {
            return status switch
            {
                OrderStatus.Cancelled => "Cancelled \u00B7 stock released",
                OrderStatus.Received => "Collected \u00B7 order complete",
                _ => "Cancellation closes once packing starts"
            };
        }

        private string StationName(string stationId)
        {
            return _stations.FirstOrDefault(s => s.Id == stationId)?.Name ?? "Pickup station";
        }

        private static int ItemCount(Order order)
        {
            return order.Lines == null ? 0 : order.Lines.Sum(line => line.Qty);
        }

        private VisualElement BuildPipeline()
        {
            var pipeline = Ui.Col("section");
            pipeline.Add(Ui.SectionHead("The order pipeline", "Seven checkpoints",
                Ui.Text("UTC stored \u00B7 Lagos displayed", "section-note")));

            var card = Ui.Col("card", "pipeline-card");
            var flow = Ui.Row("pipeline", "wrap");
            for (int i = 0; i < Statuses.Length; i++)
            {
                var step = Ui.Col("pipeline-step");
                step.Add(Ui.Text((i + 1).ToString("00"), "pipeline-number"));
                step.Add(Ui.Text(Statuses[i], "pipeline-name"));
                if (i <= 1)
                {
                    step.Add(Ui.Pill("cancel allowed", "pill-warn"));
                }
                else
                {
                    step.Add(Ui.Text(" ", "pipeline-spacer"));
                }

                flow.Add(step);
                if (i < Statuses.Length - 1)
                {
                    flow.Add(Ui.Text(">", "pipeline-arrow"));
                }
            }

            card.Add(flow);
            pipeline.Add(card);

            var rules = Ui.Row("grid", "grid-2");
            rules.Add(RuleCard(
                "CANCELLATION",
                "Only before packing",
                "An order can be cancelled from Placed or Confirmed. Once it reaches Packed, the cold room has started handling it."));
            rules.Add(RuleCard(
                "RECEIPT",
                "Two ways to confirm",
                "Scan the order barcode with the phone camera, or type the short code shown on the rider's screen."));
            pipeline.Add(rules);

            return pipeline;
        }

        private static VisualElement RuleCard(string kicker, string title, string copy)
        {
            var card = Ui.Col("card", "rule-card");
            card.Add(Ui.Text(kicker, "card-kicker"));
            card.Add(Ui.Text(title, "card-title"));
            card.Add(Ui.Text(copy, "card-copy"));
            return card;
        }

        private static string UrgencyClass(OrderUrgency urgency)
        {
            return urgency switch
            {
                OrderUrgency.Urgent => "pill-urgent",
                OrderUrgency.Priority => "pill-priority",
                _ => "pill-standard"
            };
        }

        private static string StatusClass(OrderStatus status)
        {
            return status switch
            {
                OrderStatus.Placed => "pill-accent",
                OrderStatus.Confirmed => "pill-standard",
                OrderStatus.AssignedToRider => "pill-priority",
                OrderStatus.InTransit => "pill-priority",
                OrderStatus.ArrivedAtPickup => "pill-standard",
                OrderStatus.Cancelled => "pill-cancelled",
                _ => "pill-soft"
            };
        }
    }
}
