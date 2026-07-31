import SwiftUI

struct PasteBarView: View {
    @ObservedObject var store: ClipboardStore
    @ObservedObject var ui: PasteUIState
    let actions: PasteActions

    var body: some View {
        let items = ui.filtered(store.items)

        VStack(spacing: 0) {
            headerBar
            Divider().opacity(0.4)
            if items.isEmpty {
                emptyState
            } else {
                cards(items)
            }
        }
        .background(VisualEffectBackground())
        .onAppear {
            ui.ensureValidSelection(items)
        }
        // Keep the selection valid if the list changes while the bar is open
        // (a background capture, a prune, or a bump that reorders items).
        .onChange(of: items.map(\.id)) { _, _ in
            ui.ensureValidSelection(items)
        }
    }

    // MARK: - Header

    private var resultCount: Int { ui.filtered(store.items).count }

    private var headerBar: some View {
        ZStack {
            searchField
                .frame(maxWidth: 380)

            HStack(spacing: 14) {
                deleteHint
                Spacer()
                Button {
                    actions.newTextItem()
                } label: {
                    Image(systemName: "plus")
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help(L("bar.new_item.help"))

                Button {
                    actions.showSettings()
                } label: {
                    Image(systemName: "gearshape")
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help(L("bar.settings.help"))
            }
        }
        .padding(.horizontal, 16)
        .frame(height: 40)
    }

    /// Reminder that ⌫ removes the highlighted card — shown only while the list
    /// holds focus, i.e. exactly when the key does that (while typing a query
    /// ⌫ edits the query instead).
    @ViewBuilder
    private var deleteHint: some View {
        if ui.focus == .list, ui.selectedID != nil, !ui.filtered(store.items).isEmpty {
            HStack(spacing: 4) {
                Text("⌫")
                    .font(.system(size: 11, weight: .semibold))
                    .padding(.horizontal, 5)
                    .padding(.vertical, 1)
                    .background(
                        RoundedRectangle(cornerRadius: 4, style: .continuous)
                            .fill(Color.primary.opacity(0.08))
                    )
                Text(L("bar.delete_hint"))
                    .font(.system(size: 11))
            }
            .foregroundStyle(.secondary)
            .fixedSize()
            .transition(.opacity)
        }
    }

    /// A search "field" that mirrors `ui.search`. Real keystrokes are captured
    /// globally by the app delegate (so a focusable TextField would double-up);
    /// this renders the query, a caret, a clear button and the result count.
    private var searchField: some View {
        let searching = !ui.search.isEmpty
        let active = searching || ui.focus == .search
        return HStack(spacing: 7) {
            Image(systemName: "magnifyingglass")
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(active ? Color.accentColor : .secondary)

            HStack(spacing: 2) {
                Text(searching ? ui.search : L("bar.placeholder"))
                    .font(.system(size: 13, weight: .medium))
                    .foregroundStyle(searching ? Color.primary : Color.secondary)
                    .lineLimit(1)
                    .truncationMode(.head)   // keep the caret end visible
                // The caret marks where the keystrokes go: it blinks only while
                // the query has focus, so ⌫ editing vs. deleting is visible.
                if ui.focus == .search { BlinkingCaret() }
            }

            if searching {
                Text("· \(Plural.results(resultCount))")
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
                    .fixedSize()
                Button {
                    clearSearch()
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 13))
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help(L("bar.clear.help"))
            }
        }
        .padding(.horizontal, 11)
        .frame(height: 28)
        .background(
            Capsule(style: .continuous)
                .fill(Color.primary.opacity(active ? 0.08 : 0.05))
        )
        .overlay(
            Capsule(style: .continuous)
                .strokeBorder(Color.accentColor.opacity(active ? 0.55 : 0), lineWidth: 1)
        )
        .animation(.easeOut(duration: 0.18), value: active)
        .contentShape(Capsule())
        .onTapGesture { ui.focus = .search }
    }

    private func clearSearch() {
        ui.search = ""
        ui.focus = .list
        ui.ensureValidSelection(store.items)
    }

    // MARK: - Cards

    private func cards(_ items: [ClipboardItem]) -> some View {
        ScrollViewReader { proxy in
            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(spacing: 14) {
                    ForEach(Array(items.enumerated()), id: \.element.id) { idx, item in
                        CardView(item: item,
                                 index: idx + 1,
                                 selected: item.id == ui.selectedID,
                                 store: store)
                            .id(item.id)
                            .contentShape(Rectangle())
                            .onTapGesture(count: 2) {
                                actions.paste(item, asPlainText: false)
                            }
                            .onTapGesture(count: 1) {
                                // Picking a card with the mouse is the same
                                // intent as arrowing to it — ⌫ deletes next.
                                ui.focus = .list
                                ui.selectedID = item.id
                            }
                            .contextMenu { contextMenu(for: item) }
                    }
                }
                .padding(.horizontal, 18)
                .padding(.vertical, 14)
            }
            .onChange(of: ui.selectedID) { _, newValue in
                guard let newValue else { return }
                withAnimation(.easeOut(duration: 0.15)) {
                    proxy.scrollTo(newValue, anchor: .center)
                }
            }
        }
    }

    @ViewBuilder
    private func contextMenu(for item: ClipboardItem) -> some View {
        Button(Lf("ctx.paste_into", actions.previousAppName)) {
            actions.paste(item, asPlainText: false)
        }
        Button(L("ctx.paste_plain")) {
            actions.paste(item, asPlainText: true)
        }
        Button(L("ctx.copy")) {
            actions.copy(item)
        }
        Divider()
        Button(L("ctx.edit")) {
            actions.edit(item)
        }
        Button(L("ctx.rename")) {
            actions.rename(item)
        }
        Button(item.pinned ? L("ctx.unpin") : L("ctx.pin")) {
            actions.togglePin(item)
        }
        Divider()
        Button(L("ctx.preview")) {
            actions.preview(item)
        }
        Divider()
        Button(L("ctx.delete"), role: .destructive) {
            actions.delete(item)
        }
    }

    // MARK: - Empty

    private var emptyState: some View {
        VStack(spacing: 8) {
            Image(systemName: ui.search.isEmpty ? "doc.on.clipboard" : "magnifyingglass")
                .font(.system(size: 36))
                .foregroundStyle(.secondary)
            Text(ui.search.isEmpty ? L("bar.empty") : L("bar.no_results"))
                .font(.system(size: 14))
                .foregroundStyle(.secondary)
            if !ui.search.isEmpty {
                Text(String(format: L("bar.query"), ui.search))
                    .font(.system(size: 12))
                    .foregroundStyle(.tertiary)
                    .lineLimit(1)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

/// A thin caret that blinks while the user is searching, signalling that the
/// bar is capturing keystrokes.
private struct BlinkingCaret: View {
    @State private var visible = true

    var body: some View {
        RoundedRectangle(cornerRadius: 1)
            .fill(Color.accentColor)
            .frame(width: 2, height: 14)
            .opacity(visible ? 1 : 0)
            .onAppear {
                withAnimation(.easeInOut(duration: 0.55).repeatForever(autoreverses: true)) {
                    visible = false
                }
            }
    }
}
