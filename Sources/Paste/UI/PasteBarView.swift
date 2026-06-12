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
        .onAppear { ui.ensureValidSelection(items) }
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
                Spacer()
                Button {
                    actions.newTextItem()
                } label: {
                    Image(systemName: "plus")
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help("Новый текстовый элемент (⌘N)")

                Button {
                    actions.showSettings()
                } label: {
                    Image(systemName: "gearshape")
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help("Настройки (⌘,)")
            }
        }
        .padding(.horizontal, 16)
        .frame(height: 40)
    }

    /// A search "field" that mirrors `ui.search`. Real keystrokes are captured
    /// globally by the app delegate (so a focusable TextField would double-up);
    /// this renders the query, a caret, a clear button and the result count.
    private var searchField: some View {
        let searching = !ui.search.isEmpty
        return HStack(spacing: 7) {
            Image(systemName: "magnifyingglass")
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(searching ? Color.accentColor : .secondary)

            HStack(spacing: 2) {
                Text(searching ? ui.search : "Буфер обмена")
                    .font(.system(size: 13, weight: .medium))
                    .foregroundStyle(searching ? Color.primary : Color.secondary)
                    .lineLimit(1)
                    .truncationMode(.head)   // keep the caret end visible
                if searching { BlinkingCaret() }
            }

            if searching {
                Text("· \(RussianPlural.results(resultCount))")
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
                .help("Очистить поиск (Esc)")
            }
        }
        .padding(.horizontal, 11)
        .frame(height: 28)
        .background(
            Capsule(style: .continuous)
                .fill(Color.primary.opacity(searching ? 0.08 : 0.05))
        )
        .overlay(
            Capsule(style: .continuous)
                .strokeBorder(Color.accentColor.opacity(searching ? 0.55 : 0), lineWidth: 1)
        )
        .animation(.easeOut(duration: 0.18), value: searching)
        .contentShape(Capsule())
    }

    private func clearSearch() {
        ui.search = ""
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
        Button("Вставить в \(actions.previousAppName)") {
            actions.paste(item, asPlainText: false)
        }
        Button("Вставить как обычный текст") {
            actions.paste(item, asPlainText: true)
        }
        Button("Копировать") {
            actions.copy(item)
        }
        Divider()
        Button("Редактировать") {
            actions.edit(item)
        }
        Button("Переименовать") {
            actions.rename(item)
        }
        Button(item.pinned ? "Открепить" : "Закрепить") {
            actions.togglePin(item)
        }
        Divider()
        Button("Предпросмотр") {
            actions.preview(item)
        }
        Divider()
        Button("Удалить", role: .destructive) {
            actions.delete(item)
        }
    }

    // MARK: - Empty

    private var emptyState: some View {
        VStack(spacing: 8) {
            Image(systemName: ui.search.isEmpty ? "doc.on.clipboard" : "magnifyingglass")
                .font(.system(size: 36))
                .foregroundStyle(.secondary)
            Text(ui.search.isEmpty ? "Буфер обмена пуст" : "Ничего не найдено")
                .font(.system(size: 14))
                .foregroundStyle(.secondary)
            if !ui.search.isEmpty {
                Text("по запросу «\(ui.search)»")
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
