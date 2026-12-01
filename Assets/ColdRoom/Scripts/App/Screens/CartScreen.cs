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
    public sealed class CartScreen : ScreenView
    {
        public override string Route => "cart";
        public override string NavLabel => "Cart";
        public override string Badge => "CT";
        public override string Eyebrow => "Customer \u00B7 Lagos";
        public override string Title => "Cart";
        public override string Subtitle => "Check quantities, choose a pickup station and set urgency for the whole order.";

        private readonly List<CartLine> _lines = new();
        private readonly List<Product> _products = new();
        private readonly List<PickupStation> _stations = new();

        private VisualElement _listHost;
        private VisualElement _asideHost;
        private Label _countPill;
        private string _stationId;
        private OrderUrgency _urgency = OrderUrgency.Standard;
        private string _loadError;
        private string _actionError;
        private bool _loaded;
        private bool _placing;
        private Task _saveChain = Task.CompletedTask;
        private bool _saveQueued;
        private int _requestId;

        protected override void Build(VisualElement root)
        {
            root.Add(PageHead());

            var layout = Ui.Row("two-col");
            var main = Ui.Col("two-col-main");

            var countPill = Ui.Pill("Loading\u2026", "pill-soft");
            _countPill = countPill.Q<Label>();
            main.Add(Ui.SectionHead("Your items", "Cart", countPill));

            _listHost = Ui.Col("cart-list");
            _listHost.Add(LoadingState("Loading your cart\u2026"));
            main.Add(_listHost);

            layout.Add(main);

            _asideHost = Ui.Col("two-col-aside");
            layout.Add(_asideHost);

            root.Add(layout);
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
                _listHost.Clear();
                _listHost.Add(LoadingState("Loading your cart\u2026"));
                _asideHost.Clear();
                _countPill.text = "Loading\u2026";
            }

            try
            {
                Task<IReadOnlyList<CartLine>> cartTask = Shell.Api.GetCart();
                Task<IReadOnlyList<PickupStation>> stationsTask = Shell.Api.GetStations();
                Task<IReadOnlyList<Product>> productsTask = Shell.Api.GetProducts();
                await Task.WhenAll(cartTask, stationsTask, productsTask);
                if (request != _requestId)
                {
                    return;
                }

                _stations.Clear();
                _stations.AddRange(stationsTask.Result);
                _products.Clear();
                _products.AddRange(productsTask.Result);

                _lines.Clear();
                foreach (CartLine line in cartTask.Result)
                {
                    Product product = ProductFor(line.ProductId);
                    if (product == null || product.StockQty <= 0 || line.Qty <= 0)
                    {
                        continue;
                    }

                    int qty = Math.Min(line.Qty, product.StockQty);
                    if (qty > 0)
                    {
                        _lines.Add(new CartLine { ProductId = line.ProductId, Qty = qty });
                    }
                }

                if (string.IsNullOrEmpty(_stationId) || _stations.All(s => s.Id != _stationId))
                {
                    PickupStation preferred = _stations.FirstOrDefault(s => s.Id == Shell.User.DefaultStationId);
                    _stationId = preferred?.Id ?? _stations.FirstOrDefault()?.Id;
                }

                _loaded = true;
                _actionError = null;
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
                Debug.LogWarning($"[ColdRoom] Cart load failed: {exception.Message}");
                if (request == _requestId)
                {
                    _loadError = "Your cart could not be loaded.";
                    Render();
                }
            }
        }

        private void Render()
        {
            _countPill.text = _lines.Count == 0
                ? "0 items"
                : ItemCount() == 1 ? "1 item" : $"{ItemCount()} items";

            RenderList();
            RenderSummary();
        }

        private void RenderList()
        {
            _listHost.Clear();

            if (_loadError != null)
            {
                _listHost.Add(ErrorState("Cart unavailable", _loadError, () => _ = LoadAsync()));
                return;
            }

            if (_lines.Count == 0)
            {
                _listHost.Add(EmptyState(
                    "CT",
                    "Your cart is empty",
                    "Add chilled meat, fish, poultry or produce from the shop and it will appear here.",
                    ("Browse the shop", () => Shell.Navigate("shop"))));
                return;
            }

            foreach (CartLine line in _lines)
            {
                Product product = ProductFor(line.ProductId);
                if (product == null)
                {
                    continue;
                }

                _listHost.Add(CartLineCard(product, line));
            }

            var footer = Ui.Row("cart-footer");
            footer.Add(Ui.Secondary("Continue shopping", () => Shell.Navigate("shop")));
            footer.Add(Ui.Spacer());
            footer.Add(Ui.Text("Quantities save as you go.", "fine-print"));
            _listHost.Add(footer);
        }

        private VisualElement CartLineCard(Product product, CartLine line)
        {
            var card = Ui.Col("card", "cart-line");

            var top = Ui.Row("cart-line-top", "wrap");

            var copy = Ui.Col("cart-line-copy");
            copy.Add(Ui.Text(product.Name, "cart-line-name"));
            copy.Add(Ui.Text(
                $"{Money.Format(product.PriceKobo)} / {product.Unit} \u00B7 {product.Category}",
                "cart-line-meta"));
            top.Add(copy);
            top.Add(Ui.Spacer());

            var stepper = Ui.Row("qty-stepper");
            var minus = Ui.Button("\u2212", () => AdjustQty(product.Id, -1), "qty-btn");
            minus.SetEnabled(!_placing);
            var value = Ui.Text(line.Qty.ToString(), "qty-value");
            var plus = Ui.Button("+", () => AdjustQty(product.Id, 1), "qty-btn");
            plus.SetEnabled(!_placing && line.Qty < product.StockQty);
            stepper.Add(minus);
            stepper.Add(value);
            stepper.Add(plus);
            top.Add(stepper);

            top.Add(Ui.Text(Money.Format(product.PriceKobo * line.Qty), "cart-line-total"));

            var remove = Ui.Button("Remove", () => RemoveLine(product.Id), "btn", "btn-ghost", "cart-remove");
            remove.SetEnabled(!_placing);
            top.Add(remove);

            card.Add(top);

            string stock = product.StockQty <= 1
                ? "Last one in the cold room"
                : $"{product.StockQty} {product.Unit} in stock";
            if (line.Qty >= product.StockQty)
            {
                stock = "Maximum available quantity";
            }

            card.Add(Ui.Text(stock, "cart-line-stock"));
            return card;
        }

        private void RenderSummary()
        {
            _asideHost.Clear();

            if (_loadError != null || _lines.Count == 0)
            {
                return;
            }

            var card = Ui.Col("card", "summary-card");
            card.Add(Ui.Text("ORDER SUMMARY", "summary-label"));
            card.Add(SummaryRow("Items", ItemCount().ToString()));
            card.Add(SummaryRow("Subtotal", Money.Format(SubtotalKobo())));
            card.Add(Ui.Divider());

            var total = Ui.Row("summary-total");
            total.Add(Ui.Text("Total", "summary-total-label"));
            total.Add(Ui.Spacer());
            total.Add(Ui.Text(Money.Format(SubtotalKobo()), "summary-total-value"));
            card.Add(total);

            card.Add(Ui.Text("PICKUP STATION", "card-kicker", "cart-block"));
            card.Add(StationChoices());

            card.Add(Ui.Text("URGENCY", "card-kicker", "cart-block"));
            card.Add(UrgencyChoices());

            var note = Ui.Text("One urgency applies to the whole order.", "fine-print");
            card.Add(note);

            if (!string.IsNullOrEmpty(_actionError))
            {
                card.Add(Ui.Text(_actionError, "auth-error", "cart-error"));
            }

            var submit = Ui.Primary(_placing ? "Placing order\u2026" : "Place order", () => _ = PlaceOrderAsync());
            submit.SetEnabled(!_placing && _lines.Count > 0 && !string.IsNullOrEmpty(_stationId));
            card.Add(submit);
            card.Add(Ui.Text("Pay on pickup \u00B7 stock is reserved when the order is placed.", "fine-print"));

            _asideHost.Add(card);
        }

        private VisualElement StationChoices()
        {
            var host = Ui.Col("station-choices");
            foreach (PickupStation station in _stations)
            {
                var row = Ui.Row("choice", "choice-station");
                row.EnableInClassList("active", station.Id == _stationId);

                var copy = Ui.Col("choice-copy");
                copy.Add(Ui.Text(station.Name, "choice-name"));
                row.Add(copy);
                row.Add(Ui.Spacer());
                row.Add(Ui.Text(string.IsNullOrWhiteSpace(station.Area) ? "Pickup point" : station.Area, "choice-meta"));

                string id = station.Id;
                Ui.Clickable(row, () => SelectStation(id));
                host.Add(row);
            }

            if (_stations.Count == 0)
            {
                host.Add(Ui.Text("No pickup stations are available right now.", "cart-line-meta"));
            }

            return host;
        }

        private VisualElement UrgencyChoices()
        {
            var row = Ui.Row("choice-row");
            row.Add(UrgencyChoice(OrderUrgency.Standard, "Standard", "Next slot"));
            row.Add(UrgencyChoice(OrderUrgency.Priority, "Priority", "Faster"));
            row.Add(UrgencyChoice(OrderUrgency.Urgent, "Urgent", "ASAP"));
            return row;
        }

        private VisualElement UrgencyChoice(OrderUrgency urgency, string label, string meta)
        {
            var tile = Ui.Col("choice", "choice-urgency");
            tile.EnableInClassList("active", urgency == _urgency);
            tile.Add(Ui.Text(label, "choice-name"));
            tile.Add(Ui.Text(meta, "choice-meta"));
            Ui.Clickable(tile, () => SelectUrgency(urgency));
            return tile;
        }

        private void SelectStation(string stationId)
        {
            if (_placing || stationId == _stationId)
            {
                return;
            }

            _stationId = stationId;
            _actionError = null;
            Render();
        }

        private void SelectUrgency(OrderUrgency urgency)
        {
            if (_placing || urgency == _urgency)
            {
                return;
            }

            _urgency = urgency;
            _actionError = null;
            Render();
        }

        private void AdjustQty(string productId, int delta)
        {
            if (_placing)
            {
                return;
            }

            CartLine line = _lines.FirstOrDefault(l => l.ProductId == productId);
            Product product = ProductFor(productId);
            if (line == null || product == null)
            {
                return;
            }

            int next = Math.Min(Math.Max(line.Qty + delta, 0), product.StockQty);
            if (next == line.Qty)
            {
                return;
            }

            if (next == 0)
            {
                _lines.Remove(line);
            }
            else
            {
                line.Qty = next;
            }

            _actionError = null;
            Render();
            QueueCartSave();
        }

        private void RemoveLine(string productId)
        {
            if (_placing)
            {
                return;
            }

            int removed = _lines.RemoveAll(l => l.ProductId == productId);
            if (removed == 0)
            {
                return;
            }

            _actionError = null;
            Render();
            QueueCartSave();
        }

        private void QueueCartSave()
        {
            if (_placing)
            {
                return;
            }

            _saveQueued = true;
            if (_saveChain.IsCompleted)
            {
                _saveChain = SaveQueuedAsync();
            }
        }

        private async Task SaveQueuedAsync()
        {
            while (_saveQueued && !_placing)
            {
                _saveQueued = false;
                IReadOnlyList<CartLine> snapshot = SnapshotCart();

                try
                {
                    IReadOnlyList<CartLine> saved = await Shell.Api.UpdateCart(snapshot);
                    if (_placing)
                    {
                        return;
                    }

                    if (!_saveQueued)
                    {
                        _lines.Clear();
                        _lines.AddRange(saved);
                        _actionError = null;
                        Render();
                    }
                }
                catch (ApiException exception)
                {
                    if (_placing)
                    {
                        return;
                    }

                    _saveQueued = false;
                    _actionError = exception.Message;
                    Render();
                    return;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[ColdRoom] Cart update failed: {exception.Message}");
                    if (_placing)
                    {
                        return;
                    }

                    _saveQueued = false;
                    _actionError = "Your cart could not be saved. Try again.";
                    Render();
                    return;
                }
            }
        }

        private async Task PlaceOrderAsync()
        {
            if (_placing)
            {
                return;
            }

            if (_lines.Count == 0)
            {
                _actionError = "Add at least one item before placing an order.";
                Render();
                return;
            }

            if (string.IsNullOrEmpty(_stationId))
            {
                _actionError = "Choose a pickup station.";
                Render();
                return;
            }

            _placing = true;
            _saveQueued = false;
            _actionError = null;
            Render();

            try
            {
                await _saveChain;
                await Shell.Api.UpdateCart(SnapshotCart());
                Order order = await Shell.Api.PlaceOrder(_stationId, _urgency);

                _lines.Clear();
                _loaded = false;
                _saveQueued = false;
                Shell.ShowToast($"Order {order.PublicCode} placed");
                Shell.Navigate("orders");
            }
            catch (ApiException exception)
            {
                _actionError = exception.Message;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Place order failed: {exception.Message}");
                _actionError = "The order could not be placed. Try again.";
            }
            finally
            {
                _placing = false;
                Render();
            }
        }

        private List<CartLine> SnapshotCart()
        {
            return _lines
                .Where(line => line.Qty > 0)
                .Select(line => new CartLine { ProductId = line.ProductId, Qty = line.Qty })
                .ToList();
        }

        private Product ProductFor(string productId)
        {
            return _products.FirstOrDefault(p => p.Id == productId);
        }

        private int ItemCount()
        {
            return _lines.Sum(line => line.Qty);
        }

        private long SubtotalKobo()
        {
            long total = 0;
            foreach (CartLine line in _lines)
            {
                Product product = ProductFor(line.ProductId);
                if (product != null)
                {
                    total += product.PriceKobo * line.Qty;
                }
            }

            return total;
        }

        private static VisualElement SummaryRow(string label, string value)
        {
            var row = Ui.Row("summary-row");
            row.Add(Ui.Text(label, "summary-key"));
            row.Add(Ui.Spacer());
            row.Add(Ui.Text(value, "summary-value"));
            return row;
        }
    }
}
