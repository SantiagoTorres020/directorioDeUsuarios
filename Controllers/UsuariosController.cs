using System.Globalization;
using System.Text.Json;
using directorioDeUsuarios.Models;
using Microsoft.AspNetCore.Mvc;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace directorioDeUsuarios.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class UsuariosController : ControllerBase
    {
        private readonly HttpClient _httpClient;
        private readonly JsonSerializerOptions _jsonOptions;

        public UsuariosController()
        {
            _httpClient = new HttpClient();
            _httpClient.BaseAddress = new Uri("https://jsonplaceholder.typicode.com");
            _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");
            _httpClient.Timeout = TimeSpan.FromSeconds(30);

            _jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                WriteIndented = true
            };
        }

        // 1) GET /api/usuarios

        [HttpGet]
        public async Task<IActionResult> GetUsuarios()
        {
            var response = await _httpClient.GetAsync("/users");
            if (!response.IsSuccessStatusCode)
                return StatusCode(503, new { Error = "El servicio externo no está disponible" });

            string jsonString = await response.Content.ReadAsStringAsync();
            var usuarios = JsonSerializer.Deserialize<List<User>>(jsonString, _jsonOptions);

            if (usuarios == null)
                return StatusCode(500, new { Error = "Error al procesar los datos recibidos" });

            var ordenados = usuarios.OrderBy(u => u.Name).ToList();

            var lista = ordenados.Select(u =>
            {
                string telefono = u.Phone;
                int idx = telefono.IndexOf('x');
                if (idx != -1)
                {
                    string baseNum = telefono.Substring(0, idx).Trim();
                    string ext = telefono.Substring(idx + 1).Trim();
                    telefono = $"{baseNum} ext. {ext}";
                }

                return new
                {
                    id = u.Id,
                    nombreCompleto = u.Name,
                    username = u.Username,
                    email = u.Email,
                    ciudad = u.Address.City,
                    empresa = u.Company.Name,
                    telefono = telefono
                };
            }).ToList();

            Dictionary<string, int>? distribucion = null;
            if (lista.Count > 5)
            {
                distribucion = ordenados
                    .GroupBy(u => u.Address.City)
                    .ToDictionary(g => g.Key, g => g.Count());
            }

            var respuesta = new
            {
                totalUsuarios = lista.Count,
                distribucionPorCiudad = distribucion,
                usuarios = lista
            };

            return Ok(JsonHelper.ToJson(respuesta));
        }

        // 2A) GET /api/usuarios/ciudad?nombre=texto

        [HttpGet("ciudad")]
        public async Task<IActionResult> BuscarPorCiudad([FromQuery] string nombre)
        {
            if (string.IsNullOrWhiteSpace(nombre))
                return BadRequest(new
                {
                    Error = "Debe enviar nombre",
                    Ejemplo = "/api/usuarios/ciudad?nombre=burg"
                });

            var response = await _httpClient.GetAsync("/users");
            if (!response.IsSuccessStatusCode)
                return StatusCode(503, new { Error = "El servicio externo no está disponible" });

            string jsonString = await response.Content.ReadAsStringAsync();
            var usuarios = JsonSerializer.Deserialize<List<User>>(jsonString, _jsonOptions);

            if (usuarios == null)
                return StatusCode(500, new { Error = "Error al procesar datos" });

            var encontrados = usuarios
                .Where(u => u.Address.City.Contains(nombre, StringComparison.OrdinalIgnoreCase))
                .OrderBy(u => u.Name)
                .Select(u => new
                {
                    id = u.Id,
                    nombre = u.Name,
                    ciudad = u.Address.City,
                    coordenadas = $"{u.Address.Geo.Lat}, {u.Address.Geo.Lng}",
                    ubicacion = $"https://maps.google.com/?q={u.Address.Geo.Lat},{u.Address.Geo.Lng}"
                })
                .ToList();

            var respuesta = new
            {
                textoBuscado = nombre,
                totalEncontrados = encontrados.Count,
                usuarios = encontrados
            };

            return Ok(JsonHelper.ToJson(respuesta));
        }


        // 2B) GET /api/usuarios/cercanos?lat=&lng=&radio=

        [HttpGet("cercanos")]
        public async Task<IActionResult> BuscarCercanos(
            [FromQuery] double lat,
            [FromQuery] double lng,
            [FromQuery] double radio)
        {
            if (radio <= 0)
                return BadRequest(new
                {
                    Error = "El radio debe ser mayor a 0",
                    Ejemplo = "/api/usuarios/cercanos?lat=40.7&lng=-74&radio=500"
                });

            var response = await _httpClient.GetAsync("/users");
            if (!response.IsSuccessStatusCode)
                return StatusCode(503, new { Error = "Servicio externo no disponible" });

            string jsonString = await response.Content.ReadAsStringAsync();
            var usuarios = JsonSerializer.Deserialize<List<User>>(jsonString, _jsonOptions);

            if (usuarios == null)
                return StatusCode(500, new { Error = "Error al procesar datos" });

            var encontrados = usuarios
                .Select(u =>
                {
                    double latU = double.Parse(u.Address.Geo.Lat, CultureInfo.InvariantCulture);
                    double lngU = double.Parse(u.Address.Geo.Lng, CultureInfo.InvariantCulture);

                    double distancia = Math.Sqrt(
                        Math.Pow(latU - lat, 2) +
                        Math.Pow(lngU - lng, 2)
                    ) * 100;

                    return new { usuario = u, distanciaKm = distancia };
                })
                .Where(x => x.distanciaKm <= radio)
                .OrderBy(x => x.distanciaKm)
                .Select(x => new
                {
                    id = x.usuario.Id,
                    nombre = x.usuario.Name,
                    ciudad = x.usuario.Address.City,
                    coordenadas = $"{x.usuario.Address.Geo.Lat}, {x.usuario.Address.Geo.Lng}",
                    distanciaAproximada = $"{Math.Round(x.distanciaKm)} km",
                    ubicacion = $"https://maps.google.com/?q={x.usuario.Address.Geo.Lat},{x.usuario.Address.Geo.Lng}"
                })
                .ToList();

            var respuesta = new
            {
                centroBusqueda = new { lat, lng },
                radioBuscado = $"{radio} km",
                totalEncontrados = encontrados.Count,
                usuarios = encontrados
            };

            return Ok(JsonHelper.ToJson(respuesta));
        }

        // 3) GET /api/usuarios/{id}/tarjeta

        [HttpGet("{id}/tarjeta")]
        public async Task<IActionResult> Tarjeta(int id)
        {
            if (id <= 0 || id > 10)
                return BadRequest(new
                {
                    Error = "El id debe estar entre 1 y 10",
                    Ejemplo = "/api/usuarios/1/tarjeta"
                });

            var response = await _httpClient.GetAsync("/users");
            if (!response.IsSuccessStatusCode)
                return StatusCode(503, new { Error = "Servicio externo no disponible" });

            string jsonString = await response.Content.ReadAsStringAsync();
            var usuarios = JsonSerializer.Deserialize<List<User>>(jsonString, _jsonOptions);

            if (usuarios == null)
                return StatusCode(500, new { Error = "Error al procesar datos" });

            var u = usuarios.FirstOrDefault(x => x.Id == id);
            if (u == null)
                return NotFound(new { Error = $"Usuario {id} no existe" });

            string telefono = u.Phone;
            int idx = telefono.IndexOf('x');
            if (idx != -1)
            {
                string baseNum = telefono.Substring(0, idx).Trim();
                string ext = telefono.Substring(idx + 1).Trim();
                telefono = $"{baseNum} ext. {ext}";
            }

            string sitioWeb = u.Website;
            if (!sitioWeb.StartsWith("http"))
                sitioWeb = $"https://{sitioWeb}";

            var respuesta = new
            {
                tarjeta = new
                {
                    encabezado = new
                    {
                        nombre = u.Name.ToUpperInvariant(),
                        usuario = $"@{u.Username}"
                    },
                    contacto = new
                    {
                        email = u.Email,
                        telefono = telefono,
                        sitioWeb = sitioWeb
                    },
                    direccion = new
                    {
                        completa = $"{u.Address.Street}, {u.Address.Suite} - {u.Address.City}, {u.Address.Zipcode}",
                        geo = $"{u.Address.Geo.Lat}, {u.Address.Geo.Lng}"
                    },
                    empresa = new
                    {
                        nombre = u.Company.Name,
                        lema = $"\"{u.Company.CatchPhrase}\"",
                        giro = u.Company.Bs
                    },
                    mapa = $"https://maps.google.com/?q={u.Address.Geo.Lat},{u.Address.Geo.Lng}"
                }
            };

            return Ok(JsonHelper.ToJson(respuesta));
        }

        // 4) GET /api/usuarios/telefonos

        [HttpGet("telefonos")]
        public async Task<IActionResult> Telefonos()
        {
            var response = await _httpClient.GetAsync("/users");
            if (!response.IsSuccessStatusCode)
                return StatusCode(503, new { Error = "Servicio externo no disponible" });

            string jsonString = await response.Content.ReadAsStringAsync();
            var usuarios = JsonSerializer.Deserialize<List<User>>(jsonString, _jsonOptions);

            if (usuarios == null)
                return StatusCode(500, new { Error = "Error al procesar datos" });

            var directorio = usuarios
                .OrderBy(u => u.Name)
                .Select(u =>
                {
                    string telefonoFormateado = u.Phone;
                    bool tieneExtension = telefonoFormateado.Contains('x');

                    int idx = telefonoFormateado.IndexOf('x');
                    if (idx != -1)
                    {
                        string baseNum = telefonoFormateado.Substring(0, idx).Trim();
                        string ext = telefonoFormateado.Substring(idx + 1).Trim();
                        telefonoFormateado = $"{baseNum} ext. {ext}";
                    }

                    return new
                    {
                        id = u.Id,
                        nombre = u.Name,
                        telefonoOriginal = u.Phone,
                        telefonoFormateado = telefonoFormateado,
                        tieneExtension = tieneExtension,
                        email = u.Email
                    };
                })
                .ToList();

            int conExt = directorio.Count(d => d.tieneExtension);
            int sinExt = directorio.Count - conExt;

            var respuesta = new
            {
                totalContactos = directorio.Count,
                contactosConExtension = conExt,
                contactosSinExtension = sinExt,
                directorio = directorio
            };

            return Ok(JsonHelper.ToJson(respuesta));
        }
    }
}

// Endpoints para probar
/*
/api/usuarios
/api/usuarios/ciudad?nombre=Roscoeview
/api/usuarios/cercanos?lat=40.7128&lng=-74.0060&radio=500
/api/usuarios/1/tarjeta
/api/usuarios/telefonos
*/