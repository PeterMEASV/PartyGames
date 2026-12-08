import { BrowserRouter, Navigate, Route, Routes, useParams } from 'react-router'
import { Landing } from './app/Landing.tsx'
import { games } from './games/registry.ts'
import './App.css'

/**
 * The shell: a landing page that lists the games, and one route per game from the registry.
 * A game owns everything under its own path; the shell only decides which game is on screen.
 */
function App() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/" element={<Landing />} />
        {games.map((game) => (
          <Route key={game.id} path={`${game.path}/:code?`} element={<GameRoute id={game.id} />} />
        ))}
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </BrowserRouter>
  )
}

/** Mounts a game's component, handing it the room code from the URL if there is one. */
function GameRoute({ id }: { id: string }) {
  const { code } = useParams()
  const game = games.find((g) => g.id === id)
  if (!game) return <Navigate to="/" replace />

  const Component = game.Component
  return <Component initialCode={code ? code.toUpperCase() : undefined} />
}

export default App
