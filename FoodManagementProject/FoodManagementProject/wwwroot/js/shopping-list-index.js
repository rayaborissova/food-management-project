(function () {

    const purchaseStorageKey = "shoppingListCheckedItemIds";

    const purchaseCheckboxes = document.querySelectorAll('input[name="purchasedItemIds"]');
    const purchaseForm = document.getElementById("confirm-purchase-form");
    const purchaseInputs = document.getElementById("checked-purchase-inputs");
    const purchaseMove = document.getElementById("purchase-move");


    if (!purchaseForm || !purchaseInputs) {
        return;
    }

    let checkedItemIds = JSON.parse(sessionStorage.getItem(purchaseStorageKey) || "[]"); // while shopping you may want to edit an item quantity, this prevents losing the ticks

    //keeping only the IDs that still appear as active; another member may have already removed or moved an item to the fridge, so a tick can point to an item no longer on the list
    const activeItemIds = Array.from(purchaseCheckboxes, checkbox => checkbox.value);

    checkedItemIds = checkedItemIds.filter(id => activeItemIds.includes(id));

    function savePurchaseChecks() {
        sessionStorage.setItem(purchaseStorageKey, JSON.stringify(checkedItemIds));

        const count = checkedItemIds.length;
        purchaseForm.hidden = count === 0;
        purchaseMove.textContent = "Move " + count + " to fridge";
    }

    for (const checkbox of purchaseCheckboxes) {
        //restoring the checkmark
        checkbox.checked = checkedItemIds.includes(checkbox.value);

        checkbox.addEventListener("change", function () {
            if (checkbox.checked) {
                if (!checkedItemIds.includes(checkbox.value)) {
                    checkedItemIds.push(checkbox.value);
                }
            } else {
                checkedItemIds = checkedItemIds.filter(id => id !== checkbox.value);
            }

            savePurchaseChecks();
        });
    }
    // removing the outdated IDs
    savePurchaseChecks();

    purchaseForm.addEventListener("submit", function (event) {
        if (checkedItemIds.length === 0) {
            event.preventDefault();
            alert("Check at least one purchased item.");
            return;
        }

        purchaseInputs.replaceChildren();

        for (const id of checkedItemIds) {
            const input = document.createElement("input");

            input.type = "hidden";
            input.name = "purchasedItemIds";
            input.value = id;

            purchaseInputs.appendChild(input);
        }
    });
})();