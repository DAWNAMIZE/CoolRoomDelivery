using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using ColdRoom.Api;
using ColdRoom.Core;
using ColdRoom.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace ColdRoom.App.Screens
{
    public sealed class StorageScreen : ScreenView
    {
        public override string Route => "storage";
        public override string NavLabel => "Storage";
        public override string Badge => "ST";
        public override string Eyebrow => "Customer";
        public override string Title => "Cold storage";
        public override string Subtitle => "Send your own goods into the cold room and track every hand-off.";

        private readonly List<StorageRequest> _requests = new();

        private VisualElement _listHost;
        private Label _countPill;
        private Label _syncedNote;
        private Label _formError;
        private TextField _descriptionField;
        private TextField _weightField;
        private Button _submit;
        private bool _loaded;
        private bool _creating;
        private string _releasingId;
        private string _loadError;
        private int _requestId;

        protected override void Build(VisualElement root)
        {
            root.Add(PageHead());

            var layout = Ui.Row("two-col");
            var main = Ui.Col("two-col-main");

            main.Add(BuildRequestForm());

            var section = Ui.Col("section");
            var countPill = Ui.Pill("Loading\u2026", "pill-soft");
            _countPill = countPill.Q<Label>();
            _syncedNote = Ui.Text("Loading storage requests\u2026", "section-note");
            section.Add(Ui.SectionHead("Your storage requests", "Cold storage", countPill));

            _listHost = Ui.Col("storage-host");
            _listHost.Add(LoadingState("Loading your storage requests\u2026"));
            section.Add(_listHost);

            var footer = Ui.Row("queue-footer");
            footer.Add(_syncedNote);
            footer.Add(Ui.Spacer());
            footer.Add(Ui.Ghost("Refresh requests", () => _ = LoadAsync()));
            section.Add(footer);

            main.Add(section);
            layout.Add(main);
            layout.Add(BuildAside());

            root.Add(layout);

            var flow = Ui.Col("section");
            flow.Add(Ui.SectionHead("Storage lifecycle", "Five states"));
            var flowCard = Ui.Col("card", "pipeline-card");
            var row = Ui.Row("storage-flow", "wrap");
            string[] stages = { "Requested", "Approved", "Stored", "Release requested", "Released" };
            for (int i = 0; i < stages.Length; i++)
            {
                var stage = Ui.Col("storage-stage");
                stage.Add(Ui.Text((i + 1).ToString("00"), "pipeline-number"));
                stage.Add(Ui.Text(stages[i], "storage-stage-name"));
                row.Add(stage);
                if (i < stages.Length - 1)
                {
                    row.Add(Ui.Text(">", "pipeline-arrow"));
                }
            }

            flowCard.Add(row);
            flowCard.Add(Ui.Text(
                "A request only becomes Stored after an operator approves it and records the drop-off. Release is only possible after you ask for it.",
                "card-copy"));
            flow.Add(flowCard);
            root.Add(flow);
        }

        public override void OnShow()
        {
            _ = LoadAsync();
        }

        private VisualElement BuildRequestForm()
        {
            var request = Ui.Col("card", "storage-card");
            var top = Ui.Row("storage-top");
            top.Add(Ui.Monogram("ST", "role-mark"));
            top.Add(Ui.Spacer());
            top.Add(Ui.Pill("New request", "pill-accent"));
            request.Add(top);
            request.Add(Ui.Text("Store goods with CamaanStores", "card-title", "card-title-lg"));
            request.Add(Ui.Text(
                "Tell us what you are storing and roughly how heavy it is. An operator reviews every request before drop-off.",
                "card-copy"));

            _descriptionField = new TextField("Goods description");
            _descriptionField.AddToClassList("auth-input");
            _descriptionField.textEdition.placeholder = "e.g. 2 crates of mixed produce";
            request.Add(_descriptionField);

            _weightField = new TextField("Estimated weight (kg)");
            _weightField.AddToClassList("auth-input");
            _weightField.textEdition.placeholder = "e.g. 12";
            _weightField.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    _ = CreateAsync();
                    evt.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            request.Add(_weightField);

            _formError = Ui.Text(string.Empty, "auth-error");
            _formError.style.display = DisplayStyle.None;
            request.Add(_formError);

            _submit = Ui.Primary("Send storage request", () => _ = CreateAsync());
            request.Add(_submit);
            request.Add(Ui.Text("No payment is collected in this MVP.", "fine-print"));
            return request;
        }

        private VisualElement BuildAside()
        {
            var aside = Ui.Col("two-col-aside");
            var stations = Ui.Col("card");
            stations.Add(Ui.Text("PICKUP STATIONS", "card-kicker"));
            stations.Add(Ui.Text("Four points across Lagos", "card-title"));
            stations.Add(StationRow("Lekki Phase 1", "Island \u00B7 06:00\u201322:00"));
            stations.Add(StationRow("Yaba", "Mainland \u00B7 06:00\u201322:00"));
            stations.Add(StationRow("Ikeja", "Mainland \u00B7 06:00\u201322:00"));
            stations.Add(StationRow("Surulere", "Mainland \u00B7 06:00\u201322:00"));
            aside.Add(stations);

            var capacity = Ui.Col("card", "aside-note");
            capacity.Add(Ui.Text("CAPACITY", "card-kicker"));
            capacity.Add(Ui.Text("6 bays available", "card-title"));
            capacity.Add(Ui.Text("Storage is held between 2\u20134\u00B0C and monitored by the operator on duty.", "card-copy"));
            aside.Add(capacity);
            return aside;
        }

        private async Task LoadAsync()
        {
            int request = ++_requestId;
            _loadError = null;

            if (!_loaded)
            {
                _listHost.Clear();
                _listHost.Add(LoadingState("Loading your storage requests\u2026"));
                _countPill.text = "Loading\u2026";
                _syncedNote.text = "Loading storage requests\u2026";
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
                Debug.LogWarning($"[ColdRoom] Storage load failed: {exception.Message}");
                if (request == _requestId)
                {
                    _loadError = "Your storage requests could not be loaded.";
                    Render();
                }
            }
        }

        private void Render()
        {
            _countPill.text = _requests.Count == 1 ? "1 request" : $"{_requests.Count} requests";
            _syncedNote.text = "Lagos time \u00B7 " + LagosTime.Clock + " WAT";

            _listHost.Clear();

            if (_loadError != null)
            {
                _listHost.Add(ErrorState("Storage unavailable", _loadError, () => _ = LoadAsync()));
                return;
            }

            if (_requests.Count == 0)
            {
                _listHost.Add(EmptyState(
                    "ST",
                    "No storage requests yet",
                    "Send a request above and an operator will review it before you drop anything off.",
                    ("Refresh requests", () => _ = LoadAsync())));
                return;
            }

            foreach (StorageRequest request in _requests)
            {
                _listHost.Add(RequestCard(request));
            }
        }

        private VisualElement RequestCard(StorageRequest request)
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
            body.Add(Ui.Field("Estimated weight", Weight(request.EstimatedKg), "queue-field"));
            body.Add(Ui.Field("Requested", TimeText.Stamp(request.CreatedAt), "queue-field"));
            card.Add(body);

            bool busy = _releasingId != null;
            if (request.Status == StorageStatus.Stored)
            {
                var actions = Ui.Row("queue-actions");
                var release = Ui.Button(
                    _releasingId == request.Id ? "Requesting release\u2026" : "Request release",
                    () => _ = ReleaseAsync(request),
                    "btn", "btn-primary");
                release.SetEnabled(!busy);
                actions.Add(release);
                card.Add(actions);
                card.Add(Ui.Text("An operator will hand the goods back at your pickup station.", "storage-note"));
            }
            else
            {
                card.Add(Ui.Text(StatusNote(request.Status), "storage-note"));
            }

            return card;
        }

        private async Task CreateAsync()
        {
            if (_creating)
            {
                return;
            }

            string description = _descriptionField.value == null ? string.Empty : _descriptionField.value.Trim();
            if (description.Length < 3)
            {
                ShowFormError("Describe the goods you want to store.");
                return;
            }

            string weightText = _weightField.value == null ? string.Empty : _weightField.value.Trim();
            double kg;
            bool parsed = double.TryParse(weightText, NumberStyles.Float, CultureInfo.InvariantCulture, out kg)
                          || double.TryParse(weightText, out kg);
            if (!parsed || double.IsNaN(kg) || double.IsInfinity(kg))
            {
                ShowFormError("Enter the estimated weight in kilograms.");
                return;
            }

            if (kg <= 0 || kg > 1000)
            {
                ShowFormError("Estimated weight must be between 1 and 1000 kg.");
                return;
            }

            _creating = true;
            _formError.style.display = DisplayStyle.None;
            _submit.text = "Sending request\u2026";
            _submit.SetEnabled(false);
            _descriptionField.SetEnabled(false);
            _weightField.SetEnabled(false);

            try
            {
                StorageRequest created = await Shell.Api.CreateStorageRequest(description, kg);
                _requests.Insert(0, created);
                _loadError = null;
                _descriptionField.value = string.Empty;
                _weightField.value = string.Empty;
                Shell.ShowToast("Storage request sent for approval");
                Render();
            }
            catch (ApiException exception)
            {
                ShowFormError(exception.Message);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Storage request failed: {exception.Message}");
                ShowFormError("The storage request could not be sent. Try again.");
            }
            finally
            {
                _creating = false;
                _submit.text = "Send storage request";
                _submit.SetEnabled(true);
                _descriptionField.SetEnabled(true);
                _weightField.SetEnabled(true);
            }
        }

        private async Task ReleaseAsync(StorageRequest request)
        {
            if (_releasingId != null)
            {
                return;
            }

            _releasingId = request.Id;
            Render();

            try
            {
                StorageRequest updated = await Shell.Api.TransitionStorageRequest(
                    request.Id,
                    StorageStatus.ReleaseRequested);
                int index = _requests.FindIndex(r => r.Id == updated.Id);
                if (index >= 0)
                {
                    _requests[index] = updated;
                }

                _loadError = null;
                Shell.ShowToast($"Release requested for {Code(updated)}");
            }
            catch (ApiException exception)
            {
                Shell.ShowToast(exception.Message);
                await LoadAsync();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Release request failed: {exception.Message}");
                Shell.ShowToast("The release could not be requested. Try again.");
            }
            finally
            {
                _releasingId = null;
                Render();
            }
        }

        private void ShowFormError(string message)
        {
            _formError.text = string.IsNullOrWhiteSpace(message)
                ? "The storage request could not be sent."
                : message;
            _formError.style.display = DisplayStyle.Flex;
        }

        private static VisualElement StationRow(string name, string meta)
        {
            var row = Ui.Row("station-row");
            row.Add(Ui.Dot("station-dot"));
            var col = Ui.Col("station-copy");
            col.Add(Ui.Text(name, "station-name"));
            col.Add(Ui.Text(meta, "station-meta"));
            row.Add(col);
            return row;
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
                StorageStatus.Requested => "Waiting for an operator to review this request.",
                StorageStatus.Approved => "Approved. Drop the goods at your pickup station during opening hours.",
                StorageStatus.ReleaseRequested => "Release requested. An operator will hand the goods back at the station.",
                StorageStatus.Released => "Released \u00B7 request closed.",
                _ => string.Empty
            };
        }
    }
}
