document.querySelectorAll("table").forEach(function (table) {
    var headers = table.querySelectorAll("thead th");
    headers.forEach(function (header, index) {
        if (index === headers.length - 1 && /action/i.test(header.textContent)) return;
        if (header.textContent.trim() === "") return;

        header.style.cursor = "pointer";
        header.addEventListener("click", function () {
            var tbody = table.querySelector("tbody");
            if (!tbody) return;

            var rows = Array.from(tbody.querySelectorAll("tr")).filter(function (row) {
                return row.querySelectorAll("td").length > 1;
            });
            if (rows.length === 0) return;

            var descending = header.getAttribute("data-sort-direction") === "asc";
            headers.forEach(function (other) { other.removeAttribute("data-sort-direction"); });
            header.setAttribute("data-sort-direction", descending ? "desc" : "asc");

            rows.sort(function (a, b) {
                var aCell = a.querySelectorAll("td")[index];
                var bCell = b.querySelectorAll("td")[index];
                if (!aCell || !bCell) return 0;

                var aValue = aCell.getAttribute("data-sort") || aCell.textContent.trim();
                var bValue = bCell.getAttribute("data-sort") || bCell.textContent.trim();
                var numeric = aCell.getAttribute("data-sort-type") === "number" || bCell.getAttribute("data-sort-type") === "number";

                if (numeric) return (parseFloat(aValue) || 0) - (parseFloat(bValue) || 0);
                return aValue.localeCompare(bValue);
            });

            if (descending) rows.reverse();
            rows.forEach(function (row) { tbody.appendChild(row); });

            headers.forEach(function (other) { other.textContent = other.textContent.replace(/ [??]$/, ""); });
            header.textContent = header.textContent.replace(/ [??]$/, "") + (descending ? " ?" : " ?");
        });
    });
});
