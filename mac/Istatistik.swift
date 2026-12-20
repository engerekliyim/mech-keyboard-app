// Haftalık sayaçlar. Yalnızca adet tutulur; hangi harfe basıldığı ya da ne yazıldığı asla kaydedilmez.
// Hafta pazartesi başlar. Yeni haftada sayaçlar sıfırlanır; özeti gösterebilmek için yalnızca bir önceki hafta saklanır.
import Foundation

struct Week: Codable, Equatable {
    var start: String // pazartesi, yyyy-MM-dd
    var days = [Int](repeating: 0, count: 7)
    var hours = [Int](repeating: 0, count: 24)
    var deletes = 0
    var copies = 0
    var undos = 0
    var saves = 0

    init(start: String) { self.start = start }

    var total: Int { days.reduce(0, +) }
    var startDate: Date { Stats.keyFormat.date(from: start) ?? Date() }
}

enum Action {
    case other, delete, copy, undo, save
}

final class Stats {
    static let keyFormat: DateFormatter = {
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .gregorian)
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd"
        return f
    }()

    private let defaults = UserDefaults.standard
    private let calendar = Calendar(identifier: .gregorian)
    private var currentWeek: Week
    private var lastWeek: Week?
    private var dirty = false
    var onWeekEnded: (() -> Void)?

    init() {
        currentWeek = Stats.load("week") ?? Week(start: "")
        lastWeek = Stats.load("lastWeek")
        if currentWeek.start.isEmpty { currentWeek.start = mondayKey(Date()) }
    }

    private static func load(_ key: String) -> Week? {
        guard let data = UserDefaults.standard.data(forKey: key),
              let week = try? JSONDecoder().decode(Week.self, from: data),
              week.days.count == 7, week.hours.count == 24 else { return nil }
        return week
    }

    private func dayIndex(_ date: Date) -> Int { (calendar.component(.weekday, from: date) + 5) % 7 }

    private func mondayKey(_ date: Date) -> String {
        let monday = calendar.date(byAdding: .day, value: -dayIndex(date), to: calendar.startOfDay(for: date)) ?? date
        return Stats.keyFormat.string(from: monday)
    }

    var current: Week { roll(); return currentWeek }
    var last: Week? { roll(); return lastWeek }
    var todayIndex: Int { dayIndex(Date()) }
    var today: Int { current.days[todayIndex] }

    private func roll() {
        let key = mondayKey(Date())
        if currentWeek.start == key { return }
        let worthShowing = currentWeek.total > 0
        if worthShowing { lastWeek = currentWeek }
        currentWeek = Week(start: key)
        dirty = true
        save()
        if worthShowing { onWeekEnded?() }
    }

    func press(_ action: Action) {
        roll()
        let now = Date()
        currentWeek.days[dayIndex(now)] += 1
        currentWeek.hours[calendar.component(.hour, from: now)] += 1
        switch action {
        case .delete: currentWeek.deletes += 1
        case .copy: currentWeek.copies += 1
        case .undo: currentWeek.undos += 1
        case .save: currentWeek.saves += 1
        case .other: break
        }
        dirty = true
    }

    func save() {
        guard dirty else { return }
        let encoder = JSONEncoder()
        if let data = try? encoder.encode(currentWeek) { defaults.set(data, forKey: "week") }
        if let week = lastWeek, let data = try? encoder.encode(week) { defaults.set(data, forKey: "lastWeek") }
        dirty = false
    }
}
