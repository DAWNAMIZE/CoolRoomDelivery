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
    public sealed class RiderScreen : ScreenView
    {
        public override string Route => "rider";
        public override string NavLabel => "Deliveries";
        public override string Badge => "RD";
        public override string Eyebrow => "Rider \u00B7 Lagos";
        public override string Title => "Deliveries";
        public override string Subtitle => "Your assigned runs and the barcode you present at the pickup station.";

        private readonly List<Order> _orders = new();
        private readonly List<PickupStation> _stations = new();

        private VisualElement _host;
        private bool _loading;
        private bool _loaded;
        private int _requestId;

        protected override void Build(VisualElement root)
        {
            root.Add(PageHead());

            var layout = Ui.Row("two-col");
            var main = Ui.Col("two-col-main");
            _host = Ui.Col("delivery-host");
            _host.Add(LoadingState("Loading your deliveries\u2026"));
            main.Add(_host);
            layout.Add(main);

            var aside = Ui.Col("two-col-aside");
            var flow = Ui.Col("card");
            flow.Add(Ui.Text("RUN FLOW", "card-kicker"));
            flow.Add(Ui.Text("Station to customer", "card-title"));
            flow.Add(FlowLine("Assigned", "Operator assigns the run"));
            flow.Add(FlowLine("In transit", "You leave the station"));
            flow.Add(FlowLine("Arrived", "Customer confirms receipt"));
            flow.Add(Ui.Text("Transit actions arrive in step 8. The API already enforces the order.", "fine-print"));
            aside.Add(flow);

            var barcode = Ui.Col("card", "barcode-card");
            barcode.Add(Ui.Text("PICKUP BARCODE", "card-kicker"));
            barcode.Add(Ui.Text("Present at the station", "card-title"));
            barcode.Add(Ui.Text(
                "The customer scans the order code shown on the run card, or types the short code, to confirm receipt.",
                "card-copy"));
            aside.Add(barcode);

            layout.Add(aside);
            root.Add(layout);
        }

        public override void OnShow()
        {
            if (!_loaded && !_loading)
            {
                _ = LoadAsync();
            }
        }

        private async Task LoadAsync()
        {
            int request = ++_requestId;
            _loading = true;
            _host.Clear();
            _host.Add(LoadingState("Loading your deliveries\u2026"));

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
                    ShowError(exception.Message);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Rider load failed: {exception.Message}");
                if (request == _requestId)
                {
                    ShowError("Your deliveries could not be loaded.");
                }
            }
            finally
            {
                if (request == _requestId)
                {
                    _loading = false;
                }
            }
        }

        private void ShowError(string message)
        {
            _host.Clear();
            _host.Add(ErrorState("Deliveries unavailable", message, () => _ = LoadAsync()));
        }

        private void Render()
        {
            _host.Clear();

            List<Order> active = _orders
                .Where(o => o.Status != OrderStatus.Received && o.Status != OrderStatus.Cancelled)
                .ToList();

            if (active.Count == 0)
            {
                _host.Add(EmptyState(
                    "RD",
                    "No deliveries assigned",
                    "When an operator assigns a packed order to you, the run appears here with its pickup code.",
                    ("Refresh deliveries", () => _ = LoadAsync())));
                return;
            }

            foreach (Order order in active.OrderBy(o => o.CreatedAt, StringComparer.Ordinal))
            {
                _host.Add(DeliveryCard(order));
            }
        }

        private VisualElement DeliveryCard(Order order)
        {
            var card = Ui.Col("card", "delivery-card");

            var top = Ui.Row("queue-top");
            top.Add(Ui.Text("ASSIGNED RUN", "card-kicker"));
            top.Add(Ui.Spacer());
            top.Add(Ui.Pill(order.Urgency.ToString(), UrgencyClass(order.Urgency)));
            top.Add(Ui.Pill(order.Status.ToString(), "pill-soft"));
            card.Add(top);

            card.Add(Ui.Text(order.PublicCode, "delivery-code"));
            card.Add(Ui.Text(
                $"{StationName(order.StationId)} \u2192 {order.CustomerName ?? "Customer"}",
                "delivery-route-title"));

            var body = Ui.Row("queue-body", "wrap");
            body.Add(Ui.Field("Pickup", StationName(order.StationId), "queue-field"));
            body.Add(Ui.Field("Items", ItemCount(order) + " items", "queue-field"));
            body.Add(Ui.Field("Total", Money.Format(order.TotalKobo), "queue-field"));
            body.Add(Ui.Field("Placed", TimeText.Clock(order.CreatedAt), "queue-field"));
            card.Add(body);

            if (order.Status == OrderStatus.ArrivedAtPickup)
            {
                card.Add(PickupBarcode(order));
            }
            else
            {
                card.Add(Ui.Text(
                    "The scannable pickup code appears here when the run reaches Arrived at pickup.",
                    "fine-print"));
            }

            return card;
        }

        private static VisualElement PickupBarcode(Order order)
        {
            string payload = BarcodeScanner.PayloadFor(order.Id, order.PublicCode);

            var pass = Ui.Col("pickup-pass");
            pass.Add(Ui.Text("PICKUP BARCODE", "card-kicker"));
            pass.Add(Ui.Text("Show this at the station", "pickup-title"));
            pass.Add(Ui.Text(order.PublicCode, "pickup-code"));

            var frame = Ui.Col("barcode-frame", "pickup-frame");
            var bars = Ui.Row("barcode-bars");
            int seed = 17;
            foreach (char character in payload)
            {
                seed = unchecked(seed * 31 + character);
            }

            for (int i = 0; i < 46; i++)
            {
                seed = unchecked(seed * 1103515245 + 12345);
                int width = 1 + ((seed >> 16) & 3);
                var bar = Ui.El("barcode-bar");
                bar.style.width = width;
                bar.style.marginRight = i % 5 == 0 ? 2 : 1;
                bar.style.flexShrink = 0;
                bars.Add(bar);
            }

            frame.Add(bars);
            pass.Add(frame);

            pass.Add(Ui.Text("FULL SCAN PAYLOAD", "pickup-label"));
            pass.Add(Ui.Text(payload, "pickup-payload"));
            pass.Add(Ui.Text(
                "The customer scans this code or types the short code to confirm receipt.",
                "fine-print"));
            return pass;
        }

        private string StationName(string stationId)
        {
            return _stations.FirstOrDefault(s => s.Id == stationId)?.Name ?? "Station";
        }

        private static int ItemCount(Order order)
        {
            return order.Lines == null ? 0 : order.Lines.Sum(line => line.Qty);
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

        private static VisualElement FlowLine(string action, string copy)
        {
            var row = Ui.Row("state-line");
            row.Add(Ui.Dot("state-dot"));
            var col = Ui.Col("state-copy");
            col.Add(Ui.Text(action, "state-name"));
            col.Add(Ui.Text(copy, "state-desc"));
            row.Add(col);
            return row;
        }
    }
}
