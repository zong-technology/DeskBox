"use strict";

const reviewRoutes = document.querySelector("#review-routes");
for (const [route, title] of routes) {
  const row = document.createElement("tr");
  const heading = document.createElement("th");
  heading.scope = "row";
  heading.textContent = title;
  row.appendChild(heading);
  for (const variant of ["a", "b"]) {
    const cell = row.insertCell();
    for (const theme of ["dark", "light"]) {
      const link = document.createElement("a");
      const query = new URLSearchParams({variant, view: route, theme});
      link.href = "index.html?" + query;
      link.textContent = theme === "dark" ? "深色" : "浅色";
      link.setAttribute("aria-label", title + "，方案 " + variant.toUpperCase() + "，" + link.textContent);
      if (theme === "light") cell.append(" · ");
      cell.appendChild(link);
    }
  }
  reviewRoutes.appendChild(row);
}
