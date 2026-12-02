(function () {
    const rows = Array.from(document.querySelectorAll(".user-row"));

    // when the page has no users there is nothing to do
    if (rows.length === 0) {
        return;
    }

    const searchInput = document.getElementById("user-search");
    const shownLabel = document.getElementById("user-shown");
    const emptyMessage = document.getElementById("user-empty");

    // all the filters in the toolbar
    const state = { role: "all", status: "all", search: "" };

    function render() {
        let visible = 0;

        for (const row of rows) {
            const show = (state.role === "all" || row.dataset.role === state.role) && (state.status === "all" || row.dataset.status === state.status) && row.dataset.search.includes(state.search);

            row.hidden = !show;
            if (show) {
                visible++;
            }
        }

        emptyMessage.hidden = visible !== 0;
        shownLabel.textContent = "Showing " + visible + " of " + rows.length;
    }

    // one handler for each group (role tabs and status chips)
    function bindButtons(selector, key, dataName) {
        const buttons = Array.from(document.querySelectorAll(selector));

        for (const button of buttons) {
            button.addEventListener("click", function () {
                state[key] = button.dataset[dataName];

                for (const other of buttons) {
                    const active = other === button;
                    other.classList.toggle("is-active", active);
                    other.setAttribute("aria-pressed", String(active));
                }

                render();
            });
        }
    }

    bindButtons(".inv-tab", "role", "role"); // wanted to achieve the same look
    bindButtons(".chip-filter", "status", "status");

    searchInput.addEventListener("input", function () {
        state.search = searchInput.value.trim().toLowerCase();
        render();
    });

    render();

    // same code as the fridge's in the inventory-index.js
    // filter panel; bottom sheet on the phone and a dropdown on desktop
    const filterPanel = document.getElementById("user-filters");
    const filterOpen = document.getElementById("user-filter-open");
    const phone = window.matchMedia("(max-width: 768px)");

    function openFilters() {
        // modal on phone (dark backdrop)
        if (phone.matches) {
            filterPanel.showModal();
        } else {
            filterPanel.show();
        }
        filterOpen.setAttribute("aria-expanded", "true");
    }

    function closeFilters() {
        filterPanel.close();
    }

    filterPanel.addEventListener("close", function () {
        filterOpen.setAttribute("aria-expanded", "false");
    });

    filterOpen.addEventListener("click", function () {
        if (filterPanel.open) {
            closeFilters();
        } else {
            openFilters();
        }
    });

    filterPanel.querySelectorAll("[data-close-filter]").forEach(button => button.addEventListener("click", closeFilters));

    // a tap on the backdrop lands on the dialog element
    filterPanel.addEventListener("click", function (event) {
        if (event.target === filterPanel) {
            closeFilters();
        }
    });

    // closing the desktop dropdown on pressing Escape key
    document.addEventListener("keydown", function (event) {
        if (event.key === "Escape" && filterPanel.open) {
            closeFilters();
        }
    });

    document.addEventListener("click", function (event) {
        if (filterPanel.open && !phone.matches && !filterPanel.contains(event.target) && !filterOpen.contains(event.target)) {
            closeFilters();
        }
    });
})();