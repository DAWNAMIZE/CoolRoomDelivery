using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ColdRoom.Api;
using ColdRoom.Core;
using ColdRoom.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace ColdRoom.App.Screens
{
    public sealed class OperatorStorageScreen : ScreenView
    {
        public override string Route => "operator-storage";
        public override string NavLabel => "Storage";
        public override string Badge => "ST";
        public override string Eyebrow => "Operator \u00B7 Lagos";
        public override string Title => "Storage approvals";
        public override string Subtitle => "Approve requests, record drop-offs and release goods only after a release request.";

        private readonly List<StorageRequest> _requests = new();

        private VisualElement _metricsHost;
        private VisualElement _listHost;
        private Label _countPill;
        private bool _loaded;
        private string _busyId;
        private string _loadError;
        private int _requestId;

        protected override void Build(VisualElement root)
        {
            root.Add(PageHead());

            _metricsHost = Ui.Row("grid", "grid-3", "metric-grid");
            _metricsHost.Add(Metric("To approve", "\u2014", "loading", "metric-priority"));
            _metricsHost.Add(Metric("In cold room", "\u2014", "loading", "metric-standard"));
            _metricsHost.Add(Metric("To release", "\u2014", "loading", "metric-urgent"));
            root.Add(_metricsHost);

            var note = Ui.Row("callout", "callout-info");
            note.Add(Ui.Dot("station-dot"));
            note.Add(Ui.Text("Storage is customer-owned goods. It is separate from product orders.", "callout-text"));
            root.Add(note);

            var layout = Ui.Row("two-col");
            var main = Ui.Col("two-col-main");

            var queueHead = Ui.Row("queue-head");
            queueHead.Add(Ui.Text("STORAGE PIPELINE", "card-kicker"));
            queueHead.Add(Ui.Spacer());
            var countPill = Ui.Pill("Loading\u2026", "pill-soft");
            _countPill = countPill.Q<Label>();
            queueHead.Add(countPill);
            main.Add(queueHead);

            _listHost = Ui.Col("queue-host");
            _listHost.Add(LoadingState("Loading storage requests\u2026"));
            main.Add(_listHost);

            var footer = Ui.Row("queue-footer");
            footer.Add(Ui.Text("Transitions are validated by the mock API.", "fine-print"));
            footer.Add(Ui.Spacer());
            footer.Add(Ui.Ghost("Refresh requests", () => _ = LoadAsync()));
            main.Add(footer);

            layout.Add(main);

            var aside = Ui.Col("two-col-aside");
            var states = Ui.Col("card");
            states.Add(Ui.Text("STATES", "card-kicker"));
            states.Add(Ui.Text("Storage transitions", "card-title"));
            states.Add(StateLine("Requested", "Operator reviews the request."));
            states.Add(StateLine("Approved", "Customer can drop off goods."));
            states.Add(StateLine("Stored", "Goods are in the cold room."));
            states.Add(StateLine("Release requested", "Customer asks to collect."));
            states.Add(StateLine("Released", "Goods handed back."));
            aside.Add(states);

            var help = Ui.Col("card", "aside-note");
            help.Add(Ui.Text("GUARD RAILS", "card-kicker"));
            help.Add(Ui.Text("No skipping states", "card-title"));
            help.Add(Ui.Text(
                "Every transition is validated in the data layer. The UI only offers actions that the current state allows.",
                "card-copy"));
            aside.Add(help);

            layout.Add(aside);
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
                _listHost.Add(LoadingState("Loading storage requests\u2026"));
                _countPill.text = "Loading\u2026";
            }

            try
            {
                IReadOnlyList<StorageRequest> requests = await Shell.Api.GetStorageRequests();
                if (request != _requestId)
                {
                    return;
                }

                _requests.Clear();
                _requests.AddRange(requests);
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
                Debug.LogWarning($"[ColdRoom] Storage queue load failed: {exception.Message}");
                if (request == _requestId)
                {
                    _loadError = "The storage queue could not be loaded.";
                    Render();
                }
            }
        }

        private void Render()
        {
            int active = _requests.Count(r => r.Status != StorageStatus.Released);
            _countPill.text = active == 1 ? "1 active" : $"{active} active";

            _metricsHost.Clear();
            _metricsHost.Add(Metric(
                "To approve",
                CountValue(StorageStatus.Requested),
                "waiting for review",
                "metric-priority"));
            _metricsHost.Add(Metric(
                "In cold room",
                CountValue(StorageStatus.Stored),
                "at temperature",
                "metric-standard"));
            _metricsHost.Add(Metric(
                "To release",
                CountValue(StorageStatus.ReleaseRequested),
                "customer asked",
                "metric-urgent"));

            _listHost.Clear();

            if (_loadError != null)
            {
                _listHost.Add(ErrorState("Storage queue unavailable", _loadError, () => _ = LoadAsync()));
                return;
            }

            if (_requests.Count == 0)
            {
                _listHost.Add(EmptyState(
                    "ST",
                    "No storage requests",
                    "Customer requests appear here for approval. Refresh to check again.",
                    ("Refresh requests", () => _ = LoadAsync())));
                return;
            }

            List<StorageRequest> queue = _requests
                .OrderBy(r => StatusRank(r.Status))
                .ThenBy(r => r.CreatedAt, StringComparer.Ordinal)
                .ToList();

            foreach (StorageRequest request in queue)
            {
                _listHost.Add(StorageRow(request));
            }
        }

        private VisualElement StorageRow(StorageRequest request)
        {
            var card = Ui.Col("card", "storage-row");

            var top = Ui.Row("queue-top", "wrap");
            top.Add(Ui.Text(Code(request), "queue-code"));
            top.Add(Ui.Pill(StatusLabel(request.Status), StatusClass(request.Status)));
            top.Add(Ui.Spacer());
            top.Add(Ui.Text(TimeText.Age(request.CreatedAt) + " old", "queue-age"));
            card.Add(top);

            card.Add(Ui.Text(
                string.IsNullOrWhiteSpace(request.Description) ? "Storage request" : request.Description,
                "storage-goods"));

            var body = Ui.Row("queue-body", "wrap");
            body.Add(Ui.Field("Customer", string.IsNullOrWhiteSpace(request.CustomerName) ? "Customer" : request.CustomerName, "queue-field"));
            body.Add(Ui.Field("Estimated weight", Weight(request.EstimatedKg), "queue-field"));
            body.Add(Ui.Field("Requested", TimeText.Stamp(request.CreatedAt), "queue-field"));
            card.Add(body);

            StorageStatus? next = NextStatus(request.Status);
            if (next.HasValue)
            {
                var actions = Ui.Row("queue-actions");
                bool busy = _busyId != null;
                var action = Ui.Button(
                    _busyId == request.Id ? BusyLabel(next.Value) : ActionLabel(next.Value),
                    () => _ = TransitionAsync(request, next.Value),
                    "btn", "btn-primary");
                action.SetEnabled(!busy);
                actions.Add(action);
                card.Add(actions);
            }
            else
            {
                card.Add(Ui.Text(StatusNote(request.Status), "storage-note"));
            }

            return card;
        }

        private async Task TransitionAsync(StorageRequest request, StorageStatus target)
        {
            if (_busyId != null)
            {
                return;
            }

            _busyId = request.Id;
            Render();

            try
            {
                StorageRequest updated = await Shell.Api.TransitionStorageRequest(request.Id, target);
                int index = _requests.FindIndex(r => r.Id == updated.Id);
                if (index >= 0)
                {
                    _requests[index] = updated;
                }

                Shell.ShowToast(ToastFor(updated, target));
            }
            catch (ApiException exception)
            {
                Shell.ShowToast(exception.Message);
                await LoadAsync();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Storage transition failed: {exception.Message}");
                Shell.ShowToast("The storage request could not be updated. Try again.");
            }
            finally
            {
                _busyId = null;
                Render();
            }
        }

        private static StorageStatus? NextStatus(StorageStatus status)
        {
            return status switch
            {
                StorageStatus.Requested => StorageStatus.Approved,
                StorageStatus.Approved => StorageStatus.Stored,
                StorageStatus.ReleaseRequested => StorageStatus.Released,
                _ => null
            };
        }

        private static string ActionLabel(StorageStatus target)
        {
            return target switch
            {
                StorageStatus.Approved => "Approve request",
                StorageStatus.Stored => "Mark stored",
                StorageStatus.Released => "Release goods",
                _ => "Continue"
            };
        }

        private static string BusyLabel(StorageStatus target)
        {
            return target switch
            {
                StorageStatus.Approved => "Approving\u2026",
                StorageStatus.Stored => "Recording drop-off\u2026",
                StorageStatus.Released => "Releasing\u2026",
                _ => "Working\u2026"
            };
        }

        private static string ToastFor(StorageRequest request, StorageStatus target)
        {
            return target switch
            {
                StorageStatus.Approved => $"{Code(request)} approved",
                StorageStatus.Stored => $"{Code(request)} marked as stored",
                StorageStatus.Released => $"{Code(request)} released to customer",
                _ => $"{Code(request)} updated"
            };
        }

        private string CountValue(StorageStatus status)
        {
            int count = _requests.Count(r => r.Status == status);
            return count.ToString();
        }

        private static VisualElement Metric(string label, string value, string meta, string className)
        {
            var card = Ui.Col("card", "metric-card", className);
            card.Add(Ui.Text(label.ToUpperInvariant(), "metric-label"));
            card.Add(Ui.Text(value, "metric-value"));
            card.Add(Ui.Text(meta, "metric-meta"));
            return card;
        }

        private static int StatusRank(StorageStatus status)
        {
            return status switch
            {
                StorageStatus.ReleaseRequested => 0,
                StorageStatus.Requested => 1,
                StorageStatus.Approved => 2,
                StorageStatus.Stored => 3,
                _ => 4
            };
        }

        private static string Code(StorageRequest request)
        {
            string id = request.Id ?? string.Empty;
            int dash = id.LastIndexOf('-');
            string tail = dash >= 0 && dash < id.Length - 1 ? id.Substring(dash + 1) : id;
            if (tail.Length > 6)
            {
                tail = tail.Substring(tail.Length - 6);
            }

            return "SR-" + tail.ToUpperInvariant();
        }

        private static string Weight(double kg)
        {
            return kg.ToString("0.#", CultureInfo.InvariantCulture) + " kg";
        }

        private static string StatusLabel(StorageStatus status)
        {
            return status == StorageStatus.ReleaseRequested ? "Release requested" : status.ToString();
        }

        private static string StatusClass(StorageStatus status)
        {
            return status switch
            {
                StorageStatus.Requested => "pill-accent",
                StorageStatus.Approved => "pill-warn",
                StorageStatus.Stored => "pill-standard",
                StorageStatus.ReleaseRequested => "pill-priority",
                _ => "pill-soft"
            };
        }

        private static string StatusNote(StorageStatus status)
        {
            return status switch
            {
                StorageStatus.Stored => "Waiting for the customer to request release.",
                StorageStatus.Released => "Released \u00B7 closed.",
                _ => string.Empty
            };
        }

        private static VisualElement StateLine(string state, string copy)
        {
            var row = Ui.Row("state-line");
            row.Add(Ui.Dot("state-dot"));
            var col = Ui.Col("state-copy");
            col.Add(Ui.Text(state, "state-name"));
            col.Add(Ui.Text(copy, "state-desc"));
            row.Add(col);
            return row;
        }
    }
}
